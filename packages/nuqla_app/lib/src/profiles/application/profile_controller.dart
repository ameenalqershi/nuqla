import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shared/error_message.dart';
import '../data/profile_repository.dart';

final class ProfileController extends ChangeNotifier {
  ProfileController(this.repository);
  final ProfileRepository repository;
  Profile? profile;
  bool busy = false;
  bool _disposed = false;
  String? error;
  Future<bool> _run(Future<Profile> Function() operation) async {
    if (busy) return false;
    busy = true; error = null; notifyListeners();
    try { profile = await operation(); return true; }
    catch (e) { error = errorMessage(e); return false; }
    finally { busy = false; if (!_disposed) notifyListeners(); }
  }
  Future<bool> load() => _run(repository.load);
  Future<bool> save(String name, String? email, String? phone) => _run(() => repository.save(profile!, name, email, phone));
  /// The server's answer to a change made elsewhere, such as a new phone number.
  void replace(Profile value) { profile = value; if (!_disposed) notifyListeners(); }
  @override
  void dispose() { _disposed = true; super.dispose(); }
}
