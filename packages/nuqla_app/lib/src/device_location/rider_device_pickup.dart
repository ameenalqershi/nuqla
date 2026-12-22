import 'package:nuqla_app/src/shared/app_clock.dart';
import 'dart:async';
import 'dart:math' as math;
import 'package:flutter/services.dart';
import 'package:flutter/widgets.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../shared/error_message.dart';
import 'captain_location_publisher.dart' show DeviceLocationSource, LocationSettingsSource;

final class AndroidRiderLocationSource implements DeviceLocationSource, LocationSettingsSource {
  const AndroidRiderLocationSource();
  static const channel=MethodChannel('nuqla/rider/location');
  @override
  Future<bool> authorize()async=>await channel.invokeMethod<bool>('authorize')==true;
  @override
  Future<LocationUpdate> read()async{
    final raw=await channel.invokeMapMethod<String,dynamic>('read');
    if(raw==null)throw const FormatException('No GPS observation');
    final time=raw['timeMillis'] as int;
    return LocationUpdate(point:GeoPoint(latitude:(raw['latitude'] as num).toDouble(),
        longitude:(raw['longitude'] as num).toDouble()),
      recordedAt:DateTime.fromMillisecondsSinceEpoch(time,isUtc:true),
      accuracyMeters:(raw['accuracy'] as num).toDouble(),sequence:time);
  }
  @override
  Future<void> cancel()async{await channel.invokeMethod<void>('cancel');}
  @override
  Future<bool> openSettings()async=>await channel.invokeMethod<bool>('openSettings')==true;
}

final class RiderPickupPolicy {
  RiderPickupPolicy({required this.maximumAge,required this.maximumAccuracyMeters,
      required this.maximumSnapMeters,required this.confirmationLifetime}) {
    if(maximumAge<=Duration.zero||maximumAge>const Duration(seconds:30)||
        confirmationLifetime<maximumAge||confirmationLifetime>const Duration(minutes:5)||
        !maximumAccuracyMeters.isFinite||maximumAccuracyMeters<=0||maximumAccuracyMeters>100||
        !maximumSnapMeters.isFinite||maximumSnapMeters<=0||maximumSnapMeters>250) {
      throw ArgumentError('Explicit bounded pickup policy required');
    }
  }
  final Duration maximumAge,confirmationLifetime;
  final double maximumAccuracyMeters,maximumSnapMeters;
}

/// Capture only on the explicit original pickup flow. The provider's returned
/// address is displayed, not silently substituted for the observed point.
/// Neither coordinates nor confirmation survive session changes or draft reset.
final class RiderDevicePickup extends ChangeNotifier with WidgetsBindingObserver {
  RiderDevicePickup(this.auth,this.client,this.source,this.policy):_session=auth.session{
    auth.addListener(_sessionChanged);
    WidgetsBinding.instance.addObserver(this);
    final state=WidgetsBinding.instance.lifecycleState;
    _visible=state==null||state==AppLifecycleState.resumed;
  }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  final DeviceLocationSource source;
  final RiderPickupPolicy policy;
  Session? _session;
  Address? _candidate,_confirmed;
  DateTime? _deadline;
  Timer? _expiry;
  bool _disposed=false,_visible=false,_busy=false,_authorizing=false;
  int _generation=0;
  String? error;
  /// The location is refused or switched off, and only the phone's settings change that.
  bool _off=false;
  bool get needsSettings=>_off&&source is LocationSettingsSource;
  Future<bool> openSettings()async{
    final source=this.source;
    try{return source is LocationSettingsSource&&await (source as LocationSettingsSource).openSettings();}
    catch(_){return false;}
  }
  bool get busy=>_busy;
  /// Where the phone last was, to open the maps there. It is never a pickup.
  GeoPoint? measured;
  bool get _live=>!_disposed&&!auth.busy&&!auth.restoring&&
    _session?.role=='rider'&&identical(_session,auth.session);
  bool get _valid=>_live&&_visible&&_deadline?.isAfter(appClock.now().toUtc())==true;
  Address? get candidate=>_valid?_candidate:null;
  Address? confirmed(Session session)=>_valid&&identical(session,_session)?_confirmed:null;
  bool _current(int generation)=>_live&&generation==_generation;
  static bool _point(GeoPoint p)=>p.latitude.isFinite&&p.longitude.isFinite&&
    p.latitude.abs()<=90&&p.longitude.abs()<=180;
  static double _distance(GeoPoint a,GeoPoint b){
    const rad=math.pi/180;
    final lat=(b.latitude-a.latitude)*rad,lon=(b.longitude-a.longitude)*rad;
    final h=math.pow(math.sin(lat/2),2)+math.cos(a.latitude*rad)*
        math.cos(b.latitude*rad)*math.pow(math.sin(lon/2),2);
    return 12742000*math.asin(math.sqrt(h.clamp(0.0,1.0).toDouble()));
  }
  Future<bool> capture()async{
    if(!_live||!_visible||_busy)return false;
    clear();
    final generation=_generation,session=_session!;
    _busy=true;notifyListeners();
    try{
      _authorizing=true;
      final allowed=await source.authorize();
      _authorizing=false;
      if(!_current(generation))return false;
      if(!allowed){_off=true;error='اسمح بالموقع الدقيق';return false;}
      if(!_visible){error='ارجع إلى التطبيق ثم أعد المحاولة';return false;}
      final fix=await source.read();
      if(!_current(generation)||!_visible)return false;
      final now=appClock.now().toUtc(),time=fix.recordedAt.toUtc();
      if(!_point(fix.point)||!fix.accuracyMeters.isFinite||
          fix.accuracyMeters<=0||fix.accuracyMeters>policy.maximumAccuracyMeters||
          time.isAfter(now)||now.difference(time)>policy.maximumAge||
          fix.sequence!=time.millisecondsSinceEpoch) {
        error='الموقع غير دقيق أو قديم؛ أعد المحاولة';return false;
      }
      measured=fix.point;
      final resolved=await client(session).reverseGeocode(body:fix.point);
      if(!_current(generation)||!_visible)return false;
      final deadline=time.add(policy.confirmationLifetime);
      if(!deadline.isAfter(appClock.now().toUtc())||!_point(resolved.point)||
          resolved.id=='00000000-0000-0000-0000-000000000000'||
          resolved.label.trim().isEmpty||resolved.formattedAddress.trim().isEmpty||
          _distance(fix.point,resolved.point)>policy.maximumSnapMeters) {
        error='تعذر مطابقة عنوان قريب من موقعك';return false;
      }
      _candidate=resolved;_deadline=deadline;
      _expiry=Timer(deadline.difference(appClock.now().toUtc()),clear);
      return true;
    }catch(e){
      if(_current(generation)){
        // Leaving the app also ends a reading; that is not a switched off GPS.
        _off=_visible&&e is PlatformException&&const ['gps_unavailable','permission_denied'].contains(e.code);
        error=e is ApiException?errorMessage(e):'تعذر تحديد الموقع؛ تحقق من GPS';
      }
      return false;
    }finally{
      _authorizing=false;
      if(_current(generation)){_busy=false;notifyListeners();}
    }
  }
  /// A deliberate map gesture is not a GPS measurement. It must resolve
  /// the selected coordinate through the same scoped canonical provider
  /// and cannot reuse the previously displayed confirmation.
  Future<bool> resolveManual(GeoPoint point)async {
    if(!_live||!_visible||!_point(point))return false;
    clear();
    final generation=_generation,session=_session!;
    final selectedAt=appClock.now().toUtc();
    _busy=true;notifyListeners();
    try{
      final resolved=await client(session).reverseGeocode(body:point);
      if(!_current(generation)||!_visible)return false;
      final deadline=selectedAt.add(policy.confirmationLifetime);
      if(!deadline.isAfter(appClock.now().toUtc())||!_point(resolved.point)||
          resolved.id=='00000000-0000-0000-0000-000000000000'||
          resolved.label.trim().isEmpty||resolved.formattedAddress.trim().isEmpty||
          _distance(point,resolved.point)>policy.maximumSnapMeters) {
        error='تعذر مطابقة العنوان مع النقطة المختارة';return false;
      }
      _candidate=resolved;_deadline=deadline;
      _expiry=Timer(deadline.difference(appClock.now().toUtc()),clear);
      return true;
    }catch(e){
      if(_current(generation))error=errorMessage(e);
      return false;
    }finally{
      if(_current(generation)){_busy=false;notifyListeners();}
    }
  }

  bool confirm(Address displayed){
    if(_busy||!_valid||!identical(displayed,_candidate))return false;
    _confirmed=displayed;notifyListeners();return true;
  }
  void clear(){
    if(_disposed)return;
    ++_generation;_expiry?.cancel();_candidate=null;_confirmed=null;_deadline=null;
    _busy=false;error=null;_off=false;
    unawaited(source.cancel().catchError((Object _){}));
    notifyListeners();
  }
  void _sessionChanged(){
    if(_disposed)return;
    final next=auth.busy||auth.restoring?null:auth.session;
    if(!identical(next,_session)){_session=next;measured=null;clear();}
  }
  @override
  void didChangeAppLifecycleState(AppLifecycleState state){
    _visible=state==AppLifecycleState.resumed;
    // The native permission dialog temporarily deactivates the Activity.
    if(!_visible&&!_authorizing)clear();
    else notifyListeners();
  }
  @override
  void dispose(){
    _disposed=true;++_generation;_expiry?.cancel();
    auth.removeListener(_sessionChanged);WidgetsBinding.instance.removeObserver(this);
    unawaited(source.cancel().catchError((Object _){}));super.dispose();
  }
}
