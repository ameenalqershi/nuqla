import 'dart:convert';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shared/proposal_controller.dart';

/// A price or commission change that a second staff member must approve.
final class PricingEditController extends ProposalController<PricingRule, PricingRuleInput> {
  PricingEditController(super.auth, super.client);

  @override String get readPermission => 'prc-01.listPricing';
  @override String get requestPermission => 'prc-01.requestPricingApproval';
  @override String get updatePermission => 'prc-01.updatePricing';
  @override String? requesterOf(PricingRule item) => item.pendingChange?.requesterId;
  @override PricingRuleInput? proposedOf(PricingRule item) => item.pendingChange?.input;
  @override PricingRuleInput valuesOf(PricingRule item) => pricingInput(item);
  @override String bodyOf(PricingRuleInput input) => jsonEncode(input.toJson());

  @override
  Future<bool> sendProposal(NuqlaClient api, PricingRule item, PricingRuleInput input, String key) async {
    final result = await api.requestPricingApproval(id: item.id, idempotencyKey: key, ifMatch: '"${item.version}"', body: input);
    return result.resourceId == item.id && result.status == 'pending';
  }

  @override
  Future<bool> sendApproval(NuqlaClient api, PricingRule item, PricingRuleInput input) async {
    final result = await api.updatePricing(id: item.id, ifMatch: '"${item.version}"', body: input);
    return result.id == item.id && result.version == item.version + 1;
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
