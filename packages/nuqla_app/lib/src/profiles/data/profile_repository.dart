import 'package:nuqla_api_client/nuqla_api_client.dart';

final class ProfileRepository {
  const ProfileRepository(this.api);
  final NuqlaClient api;
  Future<Profile> load() => api.getProfile();
  Future<Profile> save(Profile current, String name, String? email, String? emergencyPhone) => api.updateProfile(
    body: UpdateProfile(fullName: name, email: email, emergencyPhone: emergencyPhone), ifMatch: current.version.toString());
}
