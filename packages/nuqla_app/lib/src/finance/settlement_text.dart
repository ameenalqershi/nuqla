import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../shared/yemen_time.dart';

/// Isolated, so the sign stays before the number inside Arabic text.
String settlementNumber(Settlement s) => '\u2066#${s.id.replaceAll('-', '').substring(0, 6).toUpperCase()}\u2069';
String settlementDay(DateTime at) {
  final d = yemenTime(at);
  return '${d.day} ${yemenMonths[d.month - 1]}';
}

String settlementPeriod(Settlement s) {
  final from = yemenTime(s.periodFrom);
  final last = s.periodTo.subtract(const Duration(microseconds: 1)), to = yemenTime(last);
  return from.month == to.month && from.year == to.year
      ? '${from.day} – ${settlementDay(last)}'
      : '${settlementDay(s.periodFrom)} – ${settlementDay(last)}';
}

/// What settles the week: positive when the captain pays it, negative when the company does.
Money settlementDue(Settlement s) => s.due == null
    ? s.commission
    : Money(minorUnits: s.dueTo == 'captain' ? -s.due!.minorUnits.abs() : s.due!.minorUnits, currency: s.due!.currency);

/// The company pays this week instead of the captain.
bool owedToCaptain(Settlement s) => settlementDue(s).minorUnits < 0;
Money absoluteMoney(Money m) => Money(minorUnits: m.minorUnits.abs(), currency: m.currency);
String settlementState(Settlement s) => switch (s.status) {
  'paid' => 'مدفوعة',
  'approved' => 'بانتظار السداد',
  _ => 'قيد المراجعة',
};
