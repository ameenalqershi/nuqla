import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/error_message.dart';

enum ProposalMode { unavailable, edit, waiting, review }

/// One sensitive change of a stored item [R] with new values [I]. A staff member
/// proposes it, and a different one applies exactly the proposed values. Nothing
/// changes before that.
abstract class ProposalController<R extends Object, I extends Object> extends ChangeNotifier {
  ProposalController(this.auth, this.client) : _session = auth.session {
    auth.addListener(_sessionChanged);
  }

  final AuthController auth;
  final NuqlaClient Function(Session) client;
  Session? _session;
  R? _item;
  (String, String)? _sent;
  bool _disposed = false, busy = false, _counter = false;
  int _generation = 0;
  String? error;

  @protected
  String get readPermission;
  @protected
  String get requestPermission;
  @protected
  String get updatePermission;
  @protected
  String? requesterOf(R item);
  @protected
  I? proposedOf(R item);
  @protected
  I valuesOf(R item);
  @protected
  String bodyOf(I input);

  /// Returns whether the reply belongs to [item].
  @protected
  Future<bool> sendProposal(NuqlaClient api, R item, I input, String key);
  @protected
  Future<bool> sendApproval(NuqlaClient api, R item, I input);

  bool _may(String permission) =>
      !_disposed &&
      !auth.busy &&
      !auth.restoring &&
      _session != null &&
      identical(_session, auth.session) &&
      _session!.role == 'control' &&
      _session!.permissions.contains(permission);

  R? get item => _may(readPermission) ? _item : null;

  ProposalMode get mode {
    final current = item;
    if (current == null) return ProposalMode.unavailable;
    if (proposedOf(current) != null && !_counter) {
      if (requesterOf(current) == _session!.actorId) return ProposalMode.waiting;
      if (_may(updatePermission)) return ProposalMode.review;
    }
    return _may(requestPermission) ? ProposalMode.edit : ProposalMode.unavailable;
  }

  /// The values on the screen: the waiting proposal, otherwise the stored ones.
  I? get shown {
    final current = item;
    if (current == null) return null;
    return _counter ? valuesOf(current) : proposedOf(current) ?? valuesOf(current);
  }

  void begin(R value) {
    ++_generation;
    _item = value;
    _counter = false;
    _sent = null;
    busy = false;
    error = null;
    notifyListeners();
  }

  /// Propose other values instead of the waiting ones.
  void counter() {
    if (busy || mode != ProposalMode.review) return;
    _counter = true;
    error = null;
    notifyListeners();
  }

  Future<bool> propose(I input) => _run(ProposalMode.edit, (api, target) {
    final body = bodyOf(input);
    // A lost reply is repeated as the same command.
    if (_sent?.$2 != body) _sent = (newRequestKey(), body);
    return sendProposal(api, target, input, _sent!.$1);
  });

  Future<bool> approve() => _run(ProposalMode.review, (api, target) => sendApproval(api, target, proposedOf(target)!));

  Future<bool> _run(ProposalMode required, Future<bool> Function(NuqlaClient, R) work) async {
    if (busy || mode != required) return false;
    final generation = ++_generation, target = _item!, api = client(_session!);
    bool current() => generation == _generation && item != null;
    busy = true;
    error = null;
    notifyListeners();
    try {
      if (!await work(api, target)) throw const FormatException('Reply for another change');
      return current();
    } catch (e) {
      if (current()) {
        error = errorMessage(e);
        if (e is ApiException && e.statusCode < 500) _sent = null;
      }
      return false;
    } finally {
      if (!_disposed && generation == _generation) {
        busy = false;
        notifyListeners();
      }
    }
  }

  void _sessionChanged() {
    final next = auth.busy || auth.restoring ? null : auth.session;
    if (_disposed || identical(next, _session)) return;
    _session = next;
    ++_generation;
    _item = null;
    _sent = null;
    _counter = false;
    busy = false;
    error = null;
    notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    ++_generation;
    auth.removeListener(_sessionChanged);
    super.dispose();
  }
}
