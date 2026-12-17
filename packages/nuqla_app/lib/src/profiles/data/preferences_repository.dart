import 'package:nuqla_api_client/nuqla_api_client.dart';

/// The stored choices of the signed-in person.
final class PreferencesRepository {
  const PreferencesRepository(this._api);
  final NuqlaClient _api;

  Future<Preferences> read() => _api.getPreferences();

  Future<Preferences> switchLanguage(Preferences now) =>
      _store(now, language: now.language == 'ar' ? 'en' : 'ar', push: now.pushEnabled);

  Future<Preferences> switchPush(Preferences now) => _store(now, language: now.language, push: !now.pushEnabled);

  Future<Preferences> _store(Preferences now, {required String language, required bool push}) => _api.updatePreferences(
    body: Preferences(
      language: language,
      pushEnabled: push,
      marketingEnabled: now.marketingEnabled,
      autoTipBasisPoints: now.autoTipBasisPoints,
    ),
  );
}
