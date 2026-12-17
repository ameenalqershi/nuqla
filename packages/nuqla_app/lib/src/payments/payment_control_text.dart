/// Words and reasons that staff see around payments.
library;

const refundReasons = {
  'duplicate': 'عملية مكررة',
  'trip_cancelled': 'رحلة ملغاة',
  'wrong_amount': 'مبلغ غير صحيح',
  'service': 'مشكلة في الخدمة',
};
const refundRejections = {
  'not_justified': 'لا يوجد سبب كافٍ',
  'wrong_amount': 'المبلغ غير صحيح',
  'needs_review': 'يحتاج إلى مراجعة',
};
const withdrawalRejections = {
  'wrong_account': 'بيانات المحفظة غير صحيحة',
  'needs_review': 'يحتاج إلى مراجعة',
  'suspicious': 'نشاط غير معتاد',
};
const refundWays = {'original': 'وسيلة الدفع الأصلية', 'wallet': 'محفظة نقلة'};
String refundState(String status) => switch (status) {
  'pending' => 'بانتظار القرار',
  'approved' => 'قيد التنفيذ',
  'succeeded' => 'اكتمل',
  'failed' => 'لم يكتمل',
  'rejected' => 'مرفوض',
  _ => 'غير معروف',
};
String paymentKind(String? kind) => switch (kind) {
  'topUp' => 'شحن محفظة',
  'fare' => 'أجرة رحلة',
  'tip' => 'إكرامية',
  'refund' => 'استرداد',
  _ => 'عملية',
};

/// Keeps a Latin number in its own order inside Arabic text.
String isolated(String text) => '\u2066$text\u2069';

String reconciliationState(String status) => switch (status) {
  'matched' => 'متطابقة',
  'approved' => 'معتمدة',
  'mismatch' => 'غير متطابقة',
  _ => 'غير معروفة',
};
