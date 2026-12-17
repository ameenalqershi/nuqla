import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/error_message.dart';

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
