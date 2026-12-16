import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:flutter/widgets.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../shared/error_message.dart';

/// No location data is cached on disk. Sequence uses the original
/// observation's UTC epoch milliseconds, which remains increasing after
/// process restart and never invents a timestamp for a cached observation.
abstract interface class DeviceLocationSource {
  Future<bool> authorize();
  Future<LocationUpdate> read();
  Future<void> cancel();
}

abstract interface class BackgroundTripLocationSource implements DeviceLocationSource {
  Future<bool> startTripTracking(DateTime expiresAt);
  Future<bool> tripTrackingActive();
  Future<void> stopTripTracking();
}

final class AndroidDeviceLocationSource implements BackgroundTripLocationSource {
  const AndroidDeviceLocationSource();
  static const channel = MethodChannel('nuqla/captain/location');
  @override
  Future<bool> authorize() async => await channel.invokeMethod<bool>('authorize') == true;
  @override
  Future<LocationUpdate> read() async {
    final raw = await channel.invokeMapMethod<String,dynamic>('read');
    if (raw == null) throw StateError('No device fix');
    final time = raw['timeMillis'] as int;
    return LocationUpdate(point:GeoPoint(latitude:(raw['latitude'] as num).toDouble(),
        longitude:(raw['longitude'] as num).toDouble()),
      recordedAt:DateTime.fromMillisecondsSinceEpoch(time,isUtc:true),
      accuracyMeters:(raw['accuracy'] as num).toDouble(),sequence:time,
      headingDegrees:(raw['bearing'] as num?)?.toDouble(),
      speedMetersPerSecond:(raw['speed'] as num?)?.toDouble());
  }
  @override
  Future<void> cancel() async { await channel.invokeMethod<void>('cancel'); }
  @override
  Future<bool> startTripTracking(DateTime expiresAt) async =>
      await channel.invokeMethod<bool>('startTripTracking',{
        'expiresAt':expiresAt.millisecondsSinceEpoch,
      })==true;
  @override
  Future<bool> tripTrackingActive() async =>
      await channel.invokeMethod<bool>('tripTrackingActive')==true;
  @override
  Future<void> stopTripTracking() async {
    await channel.invokeMethod<void>('stopTripTracking');
  }

}

/// Explicit qualification settings; must be less than the server's presence,
/// meter gap and accuracy limits. The deployment owner supplies them, not
/// the client. The bounded collector never overlaps requests.
final class CaptainLocationPolicy {
  CaptainLocationPolicy({required this.interval,required this.maximumAge,required this.maximumAccuracyMeters,this.allowBackgroundTripTracking=false}) {
    if (interval < const Duration(seconds:2) || interval > const Duration(seconds:20) ||
        maximumAge < interval || maximumAge > const Duration(seconds:30) ||
        !maximumAccuracyMeters.isFinite || maximumAccuracyMeters <= 0 || maximumAccuracyMeters > 100) {
      throw ArgumentError('Invalid explicit foreground GPS policy');
    }
  }
  final Duration interval,maximumAge;
  final double maximumAccuracyMeters;
  final bool allowBackgroundTripTracking;
}

/// Consent- and session-bound publisher with an optional active-trip native lease. A new sample is
/// required for an arrival/start/completion request. While an offer is open,
/// heartbeat writes are paused because the server fences the offer's duty
/// revision; the server still independently validates location freshness.
final class CaptainLocationPublisher extends ChangeNotifier with WidgetsBindingObserver {
  CaptainLocationPublisher(this.send,this.auth,this.source,this.policy,{this.verifyMeteredTrip}) : _session=auth.session {
    auth.addListener(_sessionChanged);
    WidgetsBinding.instance.addObserver(this);
    final state=WidgetsBinding.instance.lifecycleState;
    _foreground=state==null || state==AppLifecycleState.resumed;
  }
  final Future<void> Function(Session,LocationUpdate) send;
  final AuthController auth;
  final DeviceLocationSource source;
  final CaptainLocationPolicy policy;
  final Future<bool> Function(Session,String)? verifyMeteredTrip;
  String? _meteredTrip,_terminalMeteredTrip;
  bool _backgroundRunning=false,_backgroundAttempted=false;
  int _backgroundEpoch=0;
  Future<void>? _backgroundStop;
  BackgroundTripLocationSource? get _backgroundSource =>
      source is BackgroundTripLocationSource ? source as BackgroundTripLocationSource:null;

  bool get backgroundTracking=>_backgroundRunning&&_live&&_meteredTrip!=null;

  /// Called only for the authoritative in-progress owned trip. No service
  /// for idle-online, offered, arrived, completed or cancelled states.
  void setMeteredTrip(String? tripId) {
    if(_disposed||_meteredTrip==tripId)return;
    _endBackground();
    _meteredTrip=tripId;
    _terminalMeteredTrip=null;
    _backgroundAttempted=false;
    _tryBackground();
  }

  void _tryBackground() {
    final native=_backgroundSource;
    if(_disposed||!policy.allowBackgroundTripTracking||native==null||
        verifyMeteredTrip==null||!_foreground||!authorized||!_required||_held||
        _meteredTrip==null||_backgroundAttempted)return;
    _backgroundAttempted=true;
    final epoch=_backgroundEpoch,session=_session!;
    unawaited(() async {
      try {
        await _backgroundStop;
        if(_disposed||epoch!=_backgroundEpoch||!_live||
            !identical(session,_session)||!_foreground)return;
        final active=await native.startTripTracking(session.expiresAt);
        if(_disposed||epoch!=_backgroundEpoch||!_live||
            !identical(session,_session)) {
          // Stop is issued by the changed lease owner; a delayed reply
          // must not stop a different active trip.
          return;
        }
        _backgroundRunning=active;
        if(!active) error='التتبع في الخلفية غير متاح؛ أبق التطبيق مفتوحاً';
        _schedule(immediate:true);notifyListeners();
      } catch (_) {
        if(!_disposed&&epoch==_backgroundEpoch&&_live) {
          _backgroundRunning=false;
          error='تعذر تشغيل تتبع الرحلة في الخلفية';
          notifyListeners();
        }
      }
    }());
  }

  void _endBackground() {
    ++_backgroundEpoch;
    final native=_backgroundSource;
    final attempted=_backgroundAttempted||_backgroundRunning;
    _backgroundRunning=false;
    if(native!=null&&attempted) {
      _backgroundStop=native.stopTripTracking().catchError((Object _){});
    }
  }

  Future<bool> _verifyBackground(int generation) async {
    if(_foreground)return _valid(generation);
    final native=_backgroundSource,id=_meteredTrip,session=_session;
    if(!_valid(generation)||native==null||id==null||session==null||
        verifyMeteredTrip==null)return false;
    if(!await native.tripTrackingActive()) {
      if(_valid(generation)) {
        _endBackground();_stop();
        error='توقف تتبع الرحلة في الخلفية';notifyListeners();
      }
      return false;
    }
    if(!_valid(generation))return false;
    final actual=await verifyMeteredTrip!(session,id);
    if(!_valid(generation))return false;
    if(!actual) {
      _terminalMeteredTrip=id;
      _endBackground();_stop();
      error='انتهت الرحلة أو تغيرت حالتها';notifyListeners();
      return false;
    }
    return true;
  }

  Session? _session;
  bool _disposed=false,_foreground=false,_required=false,_held=false,_authorized=false;
  bool _authorizing=false;
  int _epoch=0;
  Timer? _timer;
  Future<bool>? _flight;
  DateTime? _acceptedAt;
  DateTime? _lastSentAt;
  String? error;
  String? get backgroundNotice => policy.allowBackgroundTripTracking&&_meteredTrip!=null&&
      _backgroundAttempted&&!_backgroundRunning
      ?'التتبع في الخلفية غير نشط؛ أبق التطبيق مفتوحاً':null;
  bool get authorized=>_authorized && _live;
  bool get fresh=>authorized && _foreground && _acceptedAt!=null &&
      !_acceptedAt!.isAfter(DateTime.now().toUtc()) &&
      DateTime.now().toUtc().difference(_acceptedAt!)<=policy.maximumAge;
  bool get _live=>!_disposed && !auth.busy && !auth.restoring &&
      _session?.role=='captain' && identical(_session,auth.session) &&
      _session!.expiresAt.isAfter(DateTime.now().toUtc());
  bool get _canSend=>_live && (_foreground||backgroundTracking) && _authorized && _required && !_held &&
      (_meteredTrip==null||_meteredTrip!=_terminalMeteredTrip);
  bool _valid(int generation)=>_canSend && generation==_epoch;

  Future<bool> authorize() async {
    if (!_live || _authorizing) return false;
    if (_authorized && _foreground) { _tryBackground();return true; }
    _authorizing=true;
    final session=_session;
    try {
      final ok=await source.authorize();
      if (!_live || !identical(session,_session)) return false;
      _authorized=ok;
      _tryBackground();
      error=ok?null:'يلزم السماح بالموقع الدقيق';
      _schedule(immediate:true);
      notifyListeners();
      return ok;
    } catch (_) {
      if (_live && identical(session,_session)) {
        error='تعذر الحصول على إذن الموقع'; notifyListeners();
      }
      return false;
    } finally { _authorizing=false; }
  }

  void require(bool value) {
    if (_disposed || _required==value) return;
    _required=value;
    if (!value) { _endBackground();_stop(); }
    else _schedule(immediate:true);
  }

  /// Hold before reading or accepting an offer, or changing duty. Wait for a
  /// prior upload to settle; never start another sample during that operation.
  Future<void> hold() async {
    if (_disposed) return;
    _held=true;
    _stop(clearFresh:false);
    final pending=_flight;
    if (pending!=null) await pending;
  }
  void release() {
    if (_disposed) return;
    _held=false;
    _schedule(immediate:true);
  }

  Future<bool> ensureFresh() async {
    if (!_canSend) return false;
    final inFlight=_flight;
    if (inFlight!=null) await inFlight;
    if (!_canSend) return false;
    return _sample();
  }

  void _schedule({bool immediate=false}) {
    _timer?.cancel();
    if (!_canSend) return;
    _timer=Timer(immediate?Duration.zero:policy.interval,(){
      if (_canSend) unawaited(_sample());
      else if(!_live)_endBackground();
    });
  }

  Future<bool> _sample() {
    final existing=_flight;
    if (existing!=null) return existing;
    if (!_canSend) return Future.value(false);
    final generation=_epoch;
    _timer?.cancel();
    final run=_publish(generation);
    _flight=run;
    unawaited(run.whenComplete((){
      if (identical(_flight,run)) _flight=null;
      if (!_disposed) _schedule();
    }));
    return run;
  }

  Future<bool> _publish(int generation) async {
    try {
      final checkedInBackground=!_foreground;
      if(!await _verifyBackground(generation))return false;
      final fix=await source.read();
      if (!_valid(generation)) return false;
      final now=DateTime.now().toUtc();
      final time=fix.recordedAt.toUtc();
      if (!fix.point.latitude.isFinite || fix.point.latitude.abs()>90 ||
          !fix.point.longitude.isFinite || fix.point.longitude.abs()>180 ||
          !fix.accuracyMeters.isFinite || fix.accuracyMeters<=0 ||
          fix.accuracyMeters>policy.maximumAccuracyMeters || time.isAfter(now) ||
          now.difference(time)>policy.maximumAge || fix.sequence!=time.millisecondsSinceEpoch ||
          (_lastSentAt!=null && !time.isAfter(_lastSentAt!))) {
        throw const FormatException('Stale, inaccurate or repeated device observation');
      }
      if(!_foreground) {
        if(!checkedInBackground&&!await _verifyBackground(generation))return false;
        if(!await _backgroundSource!.tripTrackingActive()) {
          if(_valid(generation)) {
            _endBackground();_stop();
            error='توقف تتبع الرحلة في الخلفية';notifyListeners();
          }
          return false;
        }
        if(!_valid(generation))return false;
      }
      _lastSentAt=time; // never reuse a sample after an ambiguous network reply
      final session=_session!;
      await send(session,fix);
      if (!_valid(generation)) return false;
      _acceptedAt=time; error=null; notifyListeners(); return true;
    } catch (e) {
      if (_valid(generation)) {
        _acceptedAt=null;
        if(e is PlatformException&&e.code=='background_inactive') {
          _endBackground();_stop();
        }
        if ((e is PlatformException && e.code=='permission_denied') ||
            (e is ApiException && [401,403].contains(e.statusCode))) {
          _authorized=false;_endBackground();
        }
        error=e is ApiException?errorMessage(e):'الموقع الدقيق غير متاح؛ تحقق من GPS والاتصال';
        notifyListeners();
      }
      return false;
    }
  }

  void _stop({bool clearFresh=true}) {
    ++_epoch; _timer?.cancel();
    if (clearFresh) _acceptedAt=null;
    // Source cancellation is best effort; generation fencing remains mandatory.
    unawaited(source.cancel().catchError((Object _){}));
  }
  void _sessionChanged() {
    if (_disposed) return;
    final next=auth.busy||auth.restoring?null:auth.session;
    if (!identical(next,_session)) {
      _endBackground();_meteredTrip=null;_terminalMeteredTrip=null;_backgroundAttempted=false;
      _session=next; _authorized=false; _required=false; _held=false;
      _lastSentAt=null; error=null; _stop();
      notifyListeners();
    }
  }
  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (_disposed) return;
    _foreground=state==AppLifecycleState.resumed;
    if (!_foreground&&!backgroundTracking) _stop();
    else {
      if(_foreground)_tryBackground();
      _schedule(immediate:true);
    }
    notifyListeners();
  }
  @override
  void dispose() {
    _disposed=true; _endBackground();_stop();
    auth.removeListener(_sessionChanged);
    WidgetsBinding.instance.removeObserver(this);
    super.dispose();
  }
}
