import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/session_desk.dart';

final class SettingsDesk extends SessionDesk {
  SettingsDesk(super.auth, super.client);
  List<Setting>? rows;
  bool get canSee => may('adm-02.listSettings');
  bool get canEdit => may('adm-02.updateSetting');
  Future<bool> load() => run((api) async {
    final page = await api.listSettings(limit: 100);
    if (page.items.map((s) => s.key).toSet().length != page.items.length)
      throw const FormatException('Invalid settings');
    return () => rows = List.unmodifiable(page.items);
  });
  Future<Setting?> save(Setting s, String value, {bool approve = false}) async {
    Setting? saved;
    // The server checks the version, so a repeated reply can never apply a change twice.
    await command(
      'setting:${s.key}:${s.version}:$approve:$value',
      (api, _) => api.updateSetting(
        key: s.key,
        ifMatch: '${s.version}',
        body: SettingInput(value: value, approve: approve ? true : null),
      ),
      (x) {
        saved = x;
        rows = [for (final r in rows ?? const <Setting>[]) r.key == x.key ? x : r];
      },
    );
    return saved;
  }

  @override
  void forget() => rows = null;
}
