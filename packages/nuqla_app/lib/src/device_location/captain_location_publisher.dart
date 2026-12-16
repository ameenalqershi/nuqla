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

final class AndroidDeviceLocationSource implements DeviceLocationSource {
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
}

/// Explicit qualification settings; must be less than the server's presence,
/// meter gap and accuracy limits. The deployment owner supplies them, not
/// the client. The bounded collector never overlaps requests.
final class CaptainLocationPolicy {
  CaptainLocationPolicy({required this.interval,required this.maximumAge,required this.maximumAccuracyMeters}) {
    if (interval < const Duration(seconds:2) || interval > const Duration(seconds:20) ||
        maximumAge < interval || maximumAge > const Duration(seconds:30) ||
        !maximumAccuracyMeters.isFinite || maximumAccuracyMeters <= 0 || maximumAccuracyMeters > 100) {
      throw ArgumentError('Invalid explicit foreground GPS policy');
    }
  }
  final Duration interval,maximumAge;
  final double maximumAccuracyMeters;
}

/// Foreground-only, consent- and session-bound publisher. A new sample is
/// required for an arrival/start/completion request. While an offer is open,
/// heartbeat writes are paused because the server fences the offer's duty
/// revision; the server still independently validates location freshness.
final class CaptainLocationPublisher extends ChangeNotifier with WidgetsBindingObserver {
  CaptainLocationPublisher(this.send,this.auth,this.source,this.policy) : _session=auth.session {
    auth.addListener(_sessionChanged);
    WidgetsBinding.instance.addObserver(this);
    final state=WidgetsBinding.instance.lifecycleState;
    _foreground=state==null || state==AppLifecycleState.resumed;
  }
  final Future<void> Function(Session,LocationUpdate) send;
  final AuthController auth;
  final DeviceLocationSource source;
  final CaptainLocationPolicy policy;
  Session? _session;
  bool _disposed=false,_foreground=false,_required=false,_held=false,_authorized=false;
  bool _authorizing=false;
  int _epoch=0;
  Timer? _timer;
  Future<bool>? _flight;
  DateTime? _acceptedAt;
  DateTime? _lastSentAt;
  String? error;
  bool get authorized=>_authorized && _live;
  bool get fresh=>authorized && _foreground && _acceptedAt!=null &&
      !_acceptedAt!.isAfter(DateTime.now().toUtc()) &&
      DateTime.now().toUtc().difference(_acceptedAt!)<=policy.maximumAge;
  bool get _live=>!_disposed && !auth.busy && !auth.restoring &&
      _session?.role=='captain' && identical(_session,auth.session) &&
      _session!.expiresAt.isAfter(DateTime.now().toUtc());
  bool get _canSend=>_live && _foreground && _authorized && _required && !_held;
  bool _valid(int generation)=>_canSend && generation==_epoch;

  Future<bool> authorize() async {
    if (!_live || _authorizing) return false;
    if (_authorized && _foreground) return true;
    _authorizing=true;
    final session=_session;
    try {
      final ok=await source.authorize();
      if (!_live || !identical(session,_session)) return false;
      _authorized=ok;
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
    if (!value) _stop();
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
      _lastSentAt=time; // never reuse a sample after an ambiguous network reply
      final session=_session!;
      await send(session,fix);
      if (!_valid(generation)) return false;
      _acceptedAt=time; error=null; notifyListeners(); return true;
    } catch (e) {
      if (_valid(generation)) {
        _acceptedAt=null;
        if ((e is PlatformException && e.code=='permission_denied') ||
            (e is ApiException && [401,403].contains(e.statusCode))) {
          _authorized=false;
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
      _session=next; _authorized=false; _required=false; _held=false;
      _lastSentAt=null; error=null; _stop();
      notifyListeners();
    }
  }
  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (_disposed) return;
    _foreground=state==AppLifecycleState.resumed;
    if (!_foreground) _stop();
    else _schedule(immediate:true);
    notifyListeners();
  }
  @override
  void dispose() {
    _disposed=true; _stop();
    auth.removeListener(_sessionChanged);
    WidgetsBinding.instance.removeObserver(this);
    super.dispose();
  }
}
