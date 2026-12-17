import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/change_confirmation.dart';
import '../shared/error_message.dart';
import '../staff/staff_sheets.dart' show chooseFrom;

const noticeAudiences = {'captains': 'الكباتن', 'riders': 'العملاء', 'staff': 'الموظفون', 'all': 'الجميع'};

/// One operational notice: written, counted by the server, then sent to exactly those people.
final class NoticeComposer extends ChangeNotifier {
  NoticeComposer(this.auth, this.client) : _session = auth.session { auth.addListener(_sessionChanged); }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  Session? _session;
  bool _disposed = false, busy = false;
  String? error;
  List<City>? cities;
  String audience = 'captains', body = '';
  /// Null means every city.
  City? city;
  /// Until then nothing can be sent: an unchosen city must not quietly mean all of them.
  bool cityChosen = false;
  NoticePreview? preview;
  NoticeInput? _reviewed;
  String? _key;
  int? sent;

  bool get _live => !_disposed && !auth.busy && !auth.restoring && _session != null && identical(_session, auth.session);
  bool get canSend => _live && _session!.role == 'control' &&
      const ['eng-02.previewNotification', 'eng-02.sendNotification'].every(_session!.permissions.contains);
  String get cityName => city?.name ?? (cityChosen ? 'كل المدن' : 'اختر المدينة');
  String get reviewedBody => _reviewed?.body ?? '—';

  void clear() {
    audience = 'captains'; body = ''; preview = null; _reviewed = null; _key = null; sent = null; error = null;
    cityChosen = false; city = null; _onlyCity();
    _tell();
  }

  void _onlyCity() {
    final open = cities;
    if (!cityChosen && open != null && open.length == 1) { city = open.single; cityChosen = true; }
  }

  void write({String? audience, String? body}) { this.audience = audience ?? this.audience; this.body = body ?? this.body; _tell(); }
  void chooseCity(City? value) { city = value; cityChosen = true; _tell(); }

  Future<bool> loadCities() => _run((api) async {
    final open = <City>[];
    String? cursor;
    do {
      final page = await api.listCities(cursor: cursor, limit: 100);
      open.addAll(page.items.where((x) => x.enabled));
      cursor = page.nextCursor;
    } while (cursor != null);
    return () { cities = open; _onlyCity(); };
  });

  Future<bool> review(String title) async {
    if (title.trim().isEmpty || body.trim().isEmpty) { error = 'اكتب العنوان والنص'; return false; }
    final input = NoticeInput(title: title.trim(), body: body.trim(), audience: audience, cityId: city?.id);
    return _run((api) async {
      final value = await api.previewNotification(body: input);
      if (value.audience != input.audience || value.cityId != input.cityId) throw const FormatException('Unexpected preview');
      return () { preview = value; _reviewed = input; _key = newRequestKey(); };
    });
  }

  /// Repeating after a lost reply sends the same confirmation, so nobody gets the notice twice.
  Future<bool> send() async {
    final reviewed = preview, key = _key;
    if (reviewed == null || key == null) { error = 'راجع الإشعار من جديد'; return false; }
    return _run((api) async {
      await api.sendNotification(idempotencyKey: key, body: NoticeConfirmation(previewId: reviewed.id));
      return () { sent = reviewed.recipientCount; preview = null; _key = null; };
    });
  }

  Future<bool> _run(Future<VoidCallback> Function(NuqlaClient) work) async {
    if (!_live || busy) return false;
    final session = _session!;
    busy = true; error = null; _tell();
    VoidCallback? apply;
    String? failure;
    try { apply = await work(client(session)); } catch (e) { failure = errorMessage(e); }
    if (_disposed || !identical(session, _session)) return false;
    busy = false; error = failure; apply?.call(); _tell();
    return apply != null;
  }

  void _tell() { if (!_disposed) notifyListeners(); }

  void _sessionChanged() {
    final value = auth.busy || auth.restoring ? null : auth.session;
    if (_disposed || identical(value, _session)) return;
    _session = value; busy = false; cities = null;
    clear();
  }

  @override
  void dispose() { _disposed = true; auth.removeListener(_sessionChanged); super.dispose(); }
}

/// What the notice screens need from the running app.
final class NoticeHost {
  const NoticeHost({required this.notice, required this.go, required this.here, required this.field, required this.input});
  final void Function(BuildContext, String) notice;
  final void Function(BuildContext, int) go;
  final bool Function(BuildContext) here;
  final TextEditingController Function(String) field;
  final Widget Function(String key, Text original, {int? length, String? hint, bool enabled}) input;
}

/// The original control 60 and 61, and their result on control 49.
final class NoticeScreens {
  NoticeScreens(this.x, this.host);
  final NoticeComposer x;
  final NoticeHost host;

  static String people(String audience, int n) {
    final (one, two, few, many) = switch (audience) {
      'captains' => ('كابتن واحد', 'كابتنان', 'كباتن', 'كابتن'),
      'riders' => ('عميل واحد', 'عميلان', 'عملاء', 'عميلًا'),
      'staff' => ('موظف واحد', 'موظفان', 'موظفين', 'موظفًا'),
      _ => ('شخص واحد', 'شخصان', 'أشخاص', 'شخصًا'),
    };
    return switch (n) { 0 => 'لا أحد', 1 => one, 2 => two, _ => '$n ${n % 100 > 2 && n % 100 < 11 ? few : many}' };
  }

  void enter(BuildContext c, int screen) {
    if (screen != 60 || !x.canSend || x.cities != null) return;
    unawaited(x.loadCities().then((done) {
      if (!done && x.error != null && c.mounted && host.here(c)) host.notice(c, x.error!);
    }));
  }

  /// Null when the press belongs to another feature, false to open the original target.
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if (action.target == 60 && const [25, 26].contains(screen)) {
      if (!x.canSend) { host.notice(c, 'ليست لديك صلاحية إرسال الإشعارات'); return true; }
      host.field('notice-title').clear();
      x.clear();
      return false;
    }
    if (screen == 49 && x.sent != null && action.target != null) {
      Navigator.of(c).popUntil((r) => r.isFirst || !const ['/screen/49', '/screen/61', '/screen/60'].contains(r.settings.name));
      host.field('notice-title').clear();
      x.clear();
      return true;
    }
    if (action.target == null || screen != 60 && screen != 61) return null;
    switch (action.id) {
      case 'notice-audience':
        final value = await chooseFrom(c, 'الجمهور', [for (final e in noticeAudiences.entries) (e.key, e.value)]);
        if (value != null) x.write(audience: value);
        return true;
      case 'notice-city':
        final open = x.cities;
        if (open == null) { enter(c, screen); return true; }
        final value = await chooseFrom<int>(c, 'المدينة', [for (final (i, v) in open.indexed) (i, v.name), (-1, 'كل المدن')]);
        if (value != null) x.chooseCity(value < 0 ? null : open[value]);
        return true;
      case 'notice-body':
        final value = await askForText(c, 'نص الإشعار', x.body.isEmpty ? 'اكتب الرسالة' : x.body, action: 'حفظ');
        if (value != null && value.trim().isNotEmpty) x.write(body: value.trim());
        return true;
    }
    if (screen == 60 && !x.cityChosen) { host.notice(c, 'اختر المدينة أولًا'); return true; }
    if (x.busy) return true;
    if (screen == 60) {
      final done = await x.review(host.field('notice-title').text);
      if (!c.mounted || !host.here(c)) return true;
      if (!done) { if (x.error != null) host.notice(c, x.error!); return true; }
      if (x.preview!.recipientCount == 0) { host.notice(c, 'لا يوجد أحد في هذا الجمهور'); return true; }
      host.go(c, 61);
      return true;
    }
    final done = await x.send();
    if (!c.mounted || !host.here(c)) return true;
    if (done) { host.go(c, 49); } else if (x.error != null) { host.notice(c, x.error!); }
    return true;
  }

  List<ScreenAction> actions(int screen, List<ScreenAction> original) => screen != 60 ? original : [...original,
    const ScreenAction('notice-audience', 'الجمهور', Rect.fromLTWH(20, 126, 350, 75), 60),
    const ScreenAction('notice-city', 'المدينة', Rect.fromLTWH(20, 217, 350, 75), 60),
    const ScreenAction('notice-body', 'النص', Rect.fromLTWH(20, 399, 350, 75), 60),
  ];

  Widget value(String key, Text original) {
    if (key == 'notice-title') return host.input(key, original, length: 200, hint: 'عنوان الإشعار');
    return Text(text(key, original.data ?? ''), style: original.style, textDirection: TextDirection.rtl, textAlign: original.textAlign,
        textHeightBehavior: original.textHeightBehavior, maxLines: key == 'outcome-note' ? 2 : 1, overflow: TextOverflow.ellipsis);
  }

  String text(String key, String original) {
    final preview = x.preview;
    return switch (key) {
      'notice-audience' => noticeAudiences[x.audience]!,
      'notice-city' || 'notice-sent-city' => x.cityName,
      'notice-body' => x.body.isEmpty ? 'اكتب الرسالة' : x.body.replaceAll('\n', ' '),
      'notice-count' => preview == null ? 'راجع الإشعار من جديد' : people(preview.audience, preview.recipientCount),
      'notice-time' => 'الآن',
      'notice-sent-body' => x.reviewedBody.replaceAll('\n', ' '),
      'notice-confirm' => x.busy ? 'جارٍ الإرسال' : 'تأكيد الإرسال',
      'outcome-title' when x.sent != null => 'تم إرسال الإشعار',
      'outcome-note' when x.sent != null => 'يصل إلى ${people(x.audience, x.sent!)} خلال لحظات. سُجّل الإرسال في سجل التدقيق.',
      'outcome-action' when x.sent != null => 'العودة للإدارة',
      _ => original,
    };
  }
}
