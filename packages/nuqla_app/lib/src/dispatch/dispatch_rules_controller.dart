import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../pricing/application/pricing_edit_controller.dart';
import '../shared/error_message.dart';
import '../shared/numbers.dart';

/// The rules that choose which captains are offered a trip (original control screens 14 and 31).
final class DispatchRulesController extends ChangeNotifier {
  DispatchRulesController(this.auth, this.client) : _session = auth.session {
    auth.addListener(_sessionChanged);
  }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  Session? _session;
  DispatchRule? _rule;
  int _generation = 0;
  bool _disposed = false, busy = false, saved = false;
  String? error;

  bool _may(String permission) => !_disposed && !auth.busy && _session != null && identical(_session, auth.session) &&
      _session!.role == 'control' && _session!.permissions.contains(permission);
  bool get canEdit => rule != null && _may('dsp-01.updateDispatch');
  DispatchRule? get rule => _may('dsp-01.listDispatchRules') ? _rule : null;

  Future<bool> load() => _run('dsp-01.listDispatchRules', (api) async {
    final page = await api.listDispatchRules();
    return page.items.single;
  });

  Future<bool> save(DispatchRuleInput input) async {
    final current = rule;
    if (current == null) return false;
    saved = await _run('dsp-01.updateDispatch', (api) async {
      try {
        final result = await api.updateDispatch(id: current.id, ifMatch: '"${current.version}"', body: input);
        if (result.id != current.id || result.version <= current.version) throw const FormatException('Unexpected dispatch rules');
        return result;
      } on ApiException catch (e) {
        if (e.statusCode != 412) rethrow;
        // The reply of an earlier try may have been lost after the change was stored.
        final stored = (await api.listDispatchRules()).items.single;
        if (stored.version == current.version + 1 && dispatchDifferences(dispatchInput(stored), input).isEmpty) return stored;
        _rule = stored;
        rethrow;
      }
    });
    return saved;
  }
  void seen() => saved = false;

  Future<bool> _run(String permission, Future<DispatchRule> Function(NuqlaClient) send) async {
    if (busy || !_may(permission)) return false;
    final generation = ++_generation;
    busy = true; error = null; notifyListeners();
    try {
      final result = await send(client(_session!));
      if (_disposed || generation != _generation) return false;
      _rule = result;
      return true;
    } catch (e) {
      if (!_disposed && generation == _generation) error = errorMessage(e);
      return false;
    } finally {
      if (!_disposed && generation == _generation) { busy = false; notifyListeners(); }
    }
  }

  void _sessionChanged() {
    final next = auth.busy ? null : auth.session;
    if (_disposed || identical(next, _session)) return;
    _session = next; ++_generation; _rule = null; busy = false; saved = false; error = null;
    notifyListeners();
  }

  @override
  void dispose() { _disposed = true; ++_generation; auth.removeListener(_sessionChanged); super.dispose(); }
}

DispatchRuleInput dispatchInput(DispatchRule r) => DispatchRuleInput(radiusMeters: r.radiusMeters, offerTimeoutSeconds: r.offerTimeoutSeconds,
    maxAttempts: r.maxAttempts, etaWeightBasisPoints: r.etaWeightBasisPoints, distanceWeightBasisPoints: r.distanceWeightBasisPoints,
    ratingWeightBasisPoints: r.ratingWeightBasisPoints, fairnessWeightBasisPoints: r.fairnessWeightBasisPoints);

List<String> dispatchDifferences(DispatchRuleInput a, DispatchRuleInput b) {
  String percent(int v) => '${plainNumber(v, 2)}%';
  return [
    for (final (name, before, after, show) in [
      ('وقت الوصول', a.etaWeightBasisPoints, b.etaWeightBasisPoints, percent),
      ('المسافة', a.distanceWeightBasisPoints, b.distanceWeightBasisPoints, percent),
      ('التقييم', a.ratingWeightBasisPoints, b.ratingWeightBasisPoints, percent),
      ('العدالة', a.fairnessWeightBasisPoints, b.fairnessWeightBasisPoints, percent),
      ('نطاق البحث', a.radiusMeters, b.radiusMeters, (int v) => '${plainNumber(v, 3)} كم'),
      ('مهلة القبول', a.offerTimeoutSeconds, b.offerTimeoutSeconds, (int v) => '$v ثانية'),
      ('عدد الكباتن لكل رحلة', a.maxAttempts, b.maxAttempts, (int v) => '$v'),
    ])
      if (before != after) '$name: من ${show(before)} إلى ${show(after)}',
  ];
}
