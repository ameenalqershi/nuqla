import 'dart:async';
import 'package:http/http.dart' as http;
import 'package:nuqla_api_client/nuqla_api_client.dart';

/// Who may read reports, and whether an answer still belongs to its question.
/// Every part of reporting asks here before it sends or stores anything.
final class ReportScope {
  ReportScope({
    required Stream<Session?> sessionChanges,
    required Session? initial,
    required this.changed,
    required this.reset,
    required this.revoke,
  }) : _sessionChanges = sessionChanges {
    _accept(initial);
    _listen();
  }

  final Stream<Session?> _sessionChanges;

  /// Tells the screens that something changed.
  final void Function() changed;

  /// Forgets everything, the chosen report included.
  final void Function() reset;

  /// Forgets private figures after the server refused, but keeps the choice.
  final void Function() revoke;

  StreamSubscription<Session?>? _subscription;
  int _subscriptionGeneration = 0;
  bool _suspended = false;
  bool _control = false;
  Set<String> _permissions = const {};
  int generation = 0;
  bool disposed = false;

  /// The token these figures were read with.
  String? boundToken;

  bool allows(String operation) => !disposed && !_suspended && _control && _permissions.contains('adm-01.$operation');

  bool current(int since) => !disposed && since == generation;

  void _accept(Session? session) {
    _control = session?.role == 'control';
    boundToken = _control ? session!.accessToken : null;
    _permissions = _control ? Set.unmodifiable(session!.permissions) : const {};
  }

  void _listen() {
    final since = ++_subscriptionGeneration;
    void accept(Session? session) {
      if (disposed || _suspended || since != _subscriptionGeneration) return;
      bind(session);
    }

    _subscription = _sessionChanges.listen(accept, onError: (Object _) => accept(null), onDone: () => accept(null));
  }

  void _stopListening() {
    ++_subscriptionGeneration;
    final old = _subscription;
    _subscription = null;
    if (old != null) unawaited(old.cancel());
  }

  void bind(Session? session) {
    if (disposed || _suspended) return;
    _accept(session);
    _resetAndTell();
  }

  void suspend() {
    if (disposed || _suspended) return;
    _suspended = true;
    _stopListening();
    _accept(null);
    _resetAndTell();
  }

  void resume(Session session) {
    if (disposed || !_suspended || !_sessionChanges.isBroadcast) return;
    _accept(session);
    _suspended = false;
    _listen();
    _resetAndTell();
  }

  void _resetAndTell() {
    reset();
    changed();
  }

  void dispose() {
    disposed = true;
    ++generation;
    _stopListening();
    _permissions = const {};
    boundToken = null;
  }

  static bool denied(Object error) => error is ApiException && const {401, 403, 404}.contains(error.statusCode);

  static String message(Object error) {
    if (error is ApiException) {
      if (error.statusCode == 401) return 'انتهت الجلسة. أعد تسجيل الدخول.';
      if (error.statusCode == 403) return 'لا توجد صلاحية لإكمال الطلب.';
      if (error.statusCode == 503) return 'الخدمة غير متاحة حاليًا. أعد المحاولة.';
      if (error.statusCode == 429) return 'طلبات كثيرة. أعد المحاولة لاحقًا.';
    }
    if (error is TimeoutException || error is http.ClientException) return 'تعذّر الاتصال. تحقق من الإنترنت وأعد المحاولة.';
    return 'تعذّر إكمال الطلب. أعد المحاولة.';
  }
}
