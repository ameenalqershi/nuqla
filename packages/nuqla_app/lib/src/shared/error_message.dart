import 'dart:async';
import 'package:http/http.dart' as http;
import 'package:nuqla_api_client/nuqla_api_client.dart';

String errorMessage(Object error) {
  if (error is ApiException) {
    if (error.statusCode == 401) return 'انتهت الجلسة أو لم تصح بيانات الدخول. أعد تسجيل الدخول.';
    if (error.statusCode == 412) return 'تغيرت البيانات. حدّث الصفحة قبل حفظ التعديلات.';
    if (error.statusCode == 429) return 'طلبات كثيرة. انتظر قليلًا ثم أعد المحاولة.';
    return error.problem?.title ?? 'تعذّر إكمال الطلب. حاول مجددًا.';
  }
  if (error is TimeoutException || error is http.ClientException) return 'تعذّر الاتصال. تحقق من الإنترنت وأعد المحاولة.';
  return 'تعذّر إكمال العملية. حاول مجددًا.';
}
