import 'package:nuqla_app/src/shared/app_clock.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../shared/numbers.dart';
import '../shared/yemen_time.dart';
import '../shared/money_text.dart';

const promotionKinds = [
  (('percentage', 'all'), 'نسبة مئوية'),
  (('percentage', 'firstTrip'), 'نسبة مئوية لأول رحلة'),
  (('fixed', 'all'), 'مبلغ ثابت'),
  (('fixed', 'firstTrip'), 'مبلغ ثابت لأول رحلة'),
];
String promotionMoney(Money m) => moneyText(m);
String _day(DateTime at) {
  final d = yemenTime(at);
  return '${d.day} ${yemenMonths[d.month - 1]}${d.year == yemenTime(appClock.now()).year ? '' : ' ${d.year}'}';
}

/// The last day the offer still works, in Yemen.
String promotionLastDay(DateTime validTo) => _day(validTo.subtract(const Duration(microseconds: 1)));
String promotionDiscount(int? basisPoints, Money? amount, String eligibility) =>
    'خصم ${basisPoints == null ? promotionMoney(amount!) : '${plainNumber(basisPoints, 2)}%'}${eligibility == 'firstTrip' ? ' لأول رحلة' : ''}';
String promotionOffer(Promotion p) => promotionDiscount(p.discountBasisPoints, p.discountAmount, p.eligibility);
String promotionState(Promotion p) {
  final now = appClock.now().toUtc();
  return !p.validTo.isAfter(now)
      ? 'منتهٍ'
      : !p.enabled
      ? 'موقوف'
      : p.validFrom.isAfter(now)
      ? 'مجدول'
      : 'نشط';
}
