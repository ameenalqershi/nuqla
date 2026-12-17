import 'dart:convert';
import 'operating_values.dart';

final settingNames = {
  'support.phone': 'رقم الدعم',
  'demand.levels': 'حدود الطلب المنخفض والمرتفع',
  'demand.trips_per_captain': 'رحلات الكابتن في الساعة',
  'captain.weekly_goal': 'هدف الكابتن الأسبوعي',
  'invitation.reward': 'مكافأة دعوة صديق',
  'collection.transfer': 'السداد عبر حوالة',
  'collection.wallet': 'السداد عبر محفظة',
  'collection.office': 'السداد في المكتب',
  ...operatingNames,
};
const settingDetails = {
  'name': 'الجهة',
  'beneficiary': 'اسم المستفيد',
  'account': 'رقم الحساب أو الهاتف',
  'address': 'العنوان',
  'hours': 'أوقات الدوام',
};

/// What a stored value means, for the list, the confirmation and the audit log.
String settingText(String key, String value) {
  if (operatingNames.containsKey(key)) return operatingText(key, value);
  if (value.isEmpty)
    return key == 'captain.weekly_goal'
        ? 'لا يوجد هدف'
        : key == 'invitation.reward'
        ? 'لا توجد مكافأة'
        : key == 'support.phone'
        ? 'غير مسجل'
        : 'غير معروض للكباتن';
  final pair = value.split(':').map(int.tryParse).toList();
  String ratio(int basis) => '${basis / 10000}'.replaceFirst(RegExp(r'\.0$'), '');
  switch (key) {
    case 'invitation.reward' when pair.single != null:
      return 'خصم ${pair.single! ~/ 100} ر.ي لمن دعا';
    case 'support.phone':
      return '⁦$value⁩';
    case 'demand.levels' when pair.length == 2 && !pair.contains(null):
      return 'منخفض أقل من ${ratio(pair[0]!)} ومرتفع من ${ratio(pair[1]!)} طلب لكل كابتن متاح';
    case 'demand.trips_per_captain':
      return '$value في الساعة';
    case 'captain.weekly_goal' when pair.length == 2 && !pair.contains(null):
      return '${pair[0]} رحلة نقدية مقابل ${pair[1]! ~/ 100} ر.ي';
  }
  try {
    final map = jsonDecode(value) as Map<String, dynamic>;
    return [
      for (final e in settingDetails.entries)
        if (map[e.key] case final String text) '${e.value}: ⁨$text⁩',
    ].join(' • ');
  } catch (_) {
    return value;
  }
}
