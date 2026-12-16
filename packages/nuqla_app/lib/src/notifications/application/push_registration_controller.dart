import 'dart:async';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../authentication/application/auth_controller.dart';

abstract interface class PushTokenSource {
  String get platform;
  /// Asks for permission if needed. Null when the user declines.
  Future<String?> token();
  Stream<String> get changes;
}

/// Tells the server which phone belongs to the current sign-in. Failure never
/// affects the app; the next session refresh tries again.
final class PushRegistrationController {
  PushRegistrationController(this._auth,this._client,this._source){
    _auth.addListener(_sync);
    _sync();
  }
  final AuthController _auth;
  final NuqlaClient Function(Session) _client;
  final PushTokenSource _source;
  StreamSubscription<String>? _changes;
  Session? _tried;
  String? _registered;
  bool _disposed=false;

  void _sync(){
    final session=_auth.busy||_auth.restoring?null:_auth.session;
    if(_disposed||_auth.busy||_auth.restoring)return;
    if(session==null){_tried=null;_registered=null;return;}
    if(identical(session,_tried))return;
    _tried=session;
    unawaited(_register(session,null));
  }
  Future<void> _register(Session session,String? known)async{
    bool current()=>!_disposed&&identical(_auth.session,session);
    try{
      _changes??=_source.changes.listen((token){
        final now=_auth.session;
        if(!_disposed&&now!=null)unawaited(_register(now,token));
      },onError:(_){});
      final token=known??await _source.token();
      if(token==null||!current()||_registered=='${session.actorId}:$token')return;
      await _client(session).registerPushDevice(body:PushDeviceInput(token:token,platform:_source.platform));
      if(current())_registered='${session.actorId}:$token';
    }catch(_){/* The inbox stays complete without push. */}
  }
  void dispose(){_disposed=true;_auth.removeListener(_sync);unawaited(_changes?.cancel());}
}
