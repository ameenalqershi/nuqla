import 'package:nuqla_api_client/nuqla_api_client.dart';

abstract interface class SessionRepository {
  Stream<Session?> get changes;
  Future<Session?> restore();
  Future<OtpChallenge> requestOtp(String phone);
  Future<Session> verifyOtp(String challengeId, String code);
  Future<Session> adminLogin(String email, String password, String otpCode);
  Future<void> logout();
  Future<String?> accessToken();
}
