import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'screen_shell.dart';

/// One completed, unexpired session of the right role. Features that read
/// private lists open and close with it, so nothing read for one session is
/// ever shown to the next.
final class SessionGate {
  SessionGate(this.shell);

  final ScreenShell shell;
  final _followers = <void Function(Session? usable)>[];
  Session? session;

  bool _usable(Session? value) =>
      value != null && value.role == shell.role && value.expiresAt.isAfter(DateTime.now().toUtc());

  bool get open =>
      !shell.disposed &&
      !shell.auth.busy &&
      !shell.auth.restoring &&
      identical(shell.auth.session, session) &&
      _usable(session);

  /// [change] receives the new session, or null when there is none to use.
  void follow(void Function(Session? usable) change) => _followers.add(change);

  void start() {
    shell.onSessionChange(_sync);
    _sync();
  }

  void _sync() {
    if (shell.disposed) return;
    final auth = shell.auth, next = auth.busy || auth.restoring ? null : auth.session;
    if (identical(next, session)) return;
    session = next;
    for (final change in _followers) {
      change(_usable(next) ? next : null);
    }
  }
}
