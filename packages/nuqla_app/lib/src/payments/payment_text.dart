import '../shared/yemen_time.dart';

const tipShares = [0, 500, 1000, 2000, 3000];
String paymentDay(DateTime at) {
  final d = yemenTime(at);
  return '${d.day} ${yemenMonths[d.month - 1]} • ${'${d.hour}'.padLeft(2, '0')}:${'${d.minute}'.padLeft(2, '0')}';
}

String paymentState(String status) => switch (status) {
  'succeeded' => 'ناجحة',
  'pending' => 'قيد المعالجة',
  'refunded' => 'مستردة',
  'failed' => 'لم تكتمل',
  _ => 'غير معروفة',
};
String paymentFailure(String? code) => switch (code) {
  'insufficient_funds' => 'الرصيد في محفظتك الإلكترونية لا يكفي. لم يُخصم شيء.',
  'expired' => 'لم يرد مزود الدفع في الوقت المحدد. لم يُضف أي مبلغ.',
  _ => 'لم يؤكد مزود الدفع العملية. جرّب مرة أخرى أو اختر وسيلة أخرى.',
};
String withdrawalState(String status) => switch (status) {
  'pending' => 'قيد المراجعة',
  'processing' => 'قيد التحويل',
  'succeeded' => 'ناجحة',
  'rejected' => 'مرفوضة',
  'failed' => 'لم تكتمل',
  _ => 'غير معروفة',
};
String withdrawalReason(String? code) => switch (code) {
  'wrong_account' || 'account_rejected' => 'رقم المحفظة غير صحيح أو لا يستقبل التحويل. راجع البيانات ثم أعد الطلب.',
  'needs_review' => 'يحتاج الطلب إلى مراجعة. تواصل مع الدعم.',
  'suspicious' => 'أُوقف الطلب للمراجعة. تواصل مع الدعم.',
  _ => 'تعذر إكمال التحويل. راجع البيانات ثم أعد الطلب.',
};
