import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../authentication/application/auth_controller.dart';
import '../../network/request_key.dart';
import '../../shared/error_message.dart';

enum PricingEditMode { unavailable, edit, waiting, review }

/// One price or commission change. A staff member proposes it, and a different
/// one applies exactly the proposed values. Nothing changes before that.
final class PricingEditController extends ChangeNotifier {
  PricingEditController(this.auth, this.client) : _session = auth.session {
    auth.addListener(_sessionChanged);
  }

  final AuthController auth;
  final NuqlaClient Function(Session) client;
  Session? _session;
  PricingRule? _rule;
  (String, String)? _sent;
  bool _disposed = false, busy = false, _counter = false;
  int _generation = 0;
  String? error;

  bool _may(String permission) => !_disposed && !auth.busy && !auth.restoring && _session != null &&
      identical(_session, auth.session) && _session!.role == 'control' && _session!.permissions.contains(permission);

  PricingRule? get rule => _may('prc-01.listPricing') ? _rule : null;
  PricingProposal? get pending => rule?.pendingChange;

  PricingEditMode get mode {
    if (rule == null) return PricingEditMode.unavailable;
    final change = pending;
    if (change != null && !_counter) {
      if (change.requesterId == _session!.actorId) return PricingEditMode.waiting;
      if (_may('prc-01.updatePricing')) return PricingEditMode.review;
    }
    return _may('prc-01.requestPricingApproval') ? PricingEditMode.edit : PricingEditMode.unavailable;
  }

  /// The values on the screen: the waiting proposal, otherwise the stored rule.
  PricingRuleInput? get shown {
    final current = rule;
    if (current == null) return null;
    return pending != null && !_counter ? pending!.input : pricingInput(current);
  }

  void begin(PricingRule value) {
    ++_generation;
    _rule = value; _counter = false; _sent = null; busy = false; error = null;
    notifyListeners();
  }

  /// Propose other values instead of the waiting ones.
  void counter() {
    if (busy || pending == null) return;
    _counter = true; error = null;
    notifyListeners();
  }

  Future<bool> propose(PricingRuleInput input) => _run(PricingEditMode.edit, (api, target, current) async {
    final body = input.toJson().toString();
    // A lost reply is repeated as the same command.
    if (_sent?.$2 != body) _sent = (newRequestKey(), body);
    final result = await api.requestPricingApproval(id: target.id, idempotencyKey: _sent!.$1,
        ifMatch: '"${target.version}"', body: input);
    if (current() && (result.resourceId != target.id || result.status != 'pending')) {
      throw const FormatException('Invalid approval request');
    }
  });

  Future<bool> approve() => _run(PricingEditMode.review, (api, target, current) async {
    final result = await api.updatePricing(id: target.id, ifMatch: '"${target.version}"', body: target.pendingChange!.input);
    if (current() && (result.id != target.id || result.version != target.version + 1)) {
      throw const FormatException('Invalid pricing result');
    }
  });

  Future<bool> _run(PricingEditMode required,
      Future<void> Function(NuqlaClient, PricingRule, bool Function()) work) async {
    if (busy || mode != required) return false;
    final generation = ++_generation, target = _rule!, api = client(_session!);
    bool current() => generation == _generation && rule != null;
    busy = true; error = null;
    notifyListeners();
    try {
      await work(api, target, current);
      return current();
    } catch (e) {
      if (current()) {
        error = errorMessage(e);
        if (e is ApiException && e.statusCode < 500) _sent = null;
      }
      return false;
    } finally {
      if (!_disposed && generation == _generation) { busy = false; notifyListeners(); }
    }
  }

  void _sessionChanged() {
    final next = auth.busy || auth.restoring ? null : auth.session;
    if (_disposed || identical(next, _session)) return;
    _session = next; ++_generation;
    _rule = null; _sent = null; _counter = false; busy = false; error = null;
    notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true; ++_generation;
    auth.removeListener(_sessionChanged);
    super.dispose();
  }
}

PricingRuleInput pricingInput(PricingRule r) => PricingRuleInput(baseFare: r.baseFare, perKm: r.perKm, perMinute: r.perMinute,
    minimumFare: r.minimumFare, waitingPerMinute: r.waitingPerMinute, peakMultiplierBasisPoints: r.peakMultiplierBasisPoints,
    commissionBasisPoints: r.commissionBasisPoints, effectiveFrom: r.effectiveFrom, enabled: r.enabled);

/// A typed number with up to [places] decimals as an integer, or null.
/// Arabic digits are accepted and nothing is rounded.
int? scaledNumber(String text, int places) {
  final plain = text.trim().replaceAllMapped(RegExp('[٠-٩]'), (m) => '${m[0]!.codeUnitAt(0) - 0x660}').replaceAll('٫', '.');
  final match = RegExp('^([0-9]{1,9})(?:\\.([0-9]{1,$places}))?\$').firstMatch(plain);
  return match == null ? null : int.parse(match[1]! + (match[2] ?? '').padRight(places, '0'));
}

/// The reverse of [scaledNumber], without useless zeros.
String plainNumber(int value, int places) {
  final digits = value.toString().padLeft(places + 1, '0'), split = digits.length - places;
  final decimals = digits.substring(split).replaceFirst(RegExp(r'0+$'), '');
  return decimals.isEmpty ? digits.substring(0, split) : '${digits.substring(0, split)}.$decimals';
}

/// Changes start at the beginning of a day in Yemen (UTC+3, no daylight saving).
DateTime pricingStart(DateTime now, int days) {
  final local = now.toUtc().add(const Duration(hours: 3));
  return DateTime.utc(local.year, local.month, local.day + days).subtract(const Duration(hours: 3));
}

String pricingDay(DateTime value) {
  final local = value.toUtc().add(const Duration(hours: 3));
  final minutes = local.hour * 60 + local.minute;
  final clock = minutes == 0 ? '' : ' ${local.hour.toString().padLeft(2, '0')}:${local.minute.toString().padLeft(2, '0')}';
  return '${local.day}/${local.month}/${local.year}$clock';
}

/// Each changed value as one line: before, then after.
List<String> pricingDifferences(PricingRuleInput before, PricingRuleInput after) => [
  for (final (label, a, b, places, unit) in [
    ('سعر البداية', before.baseFare.minorUnits, after.baseFare.minorUnits, 2, ' ر.ي'),
    ('سعر الكيلومتر', before.perKm.minorUnits, after.perKm.minorUnits, 2, ' ر.ي'),
    ('سعر الدقيقة', before.perMinute.minorUnits, after.perMinute.minorUnits, 2, ' ر.ي'),
    ('الحد الأدنى', before.minimumFare.minorUnits, after.minimumFare.minorUnits, 2, ' ر.ي'),
    ('سعر الانتظار', before.waitingPerMinute.minorUnits, after.waitingPerMinute.minorUnits, 2, ' ر.ي'),
    ('معامل الذروة', before.peakMultiplierBasisPoints, after.peakMultiplierBasisPoints, 4, ''),
    ('العمولة', before.commissionBasisPoints, after.commissionBasisPoints, 2, '%'),
  ])
    if (a != b) '$label: من ${plainNumber(a, places)}$unit إلى ${plainNumber(b, places)}$unit',
  if (before.enabled != after.enabled) after.enabled ? 'تفعيل التسعير' : 'إيقاف التسعير',
];
