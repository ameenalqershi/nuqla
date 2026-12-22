import 'dart:async';
import 'package:http/http.dart' as http;
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'arabic_count.dart';

/// Someone else saved the same record first.
const changedMeanwhile = 'تغيرت البيانات. حدّث الصفحة قبل حفظ التعديلات.';

String errorMessage(Object error) {
  if (error is ApiException) {
    if (error.statusCode == 401) return 'انتهت الجلسة أو لم تصح بيانات الدخول. أعد تسجيل الدخول.';
    if (error.statusCode == 412) return changedMeanwhile;
    if (error.statusCode == 429) return switch (error.problem?.retryAfterSeconds) {
        null || <= 0 => 'طلبات كثيرة. انتظر قليلًا ثم أعد المحاولة.',
        final wait when wait < 60 => 'طلبات كثيرة. أعد المحاولة بعد ${countedText(wait, 'ثانية')}',
        final wait => 'طلبات كثيرة. أعد المحاولة بعد ${countedText((wait + 59) ~/ 60, 'دقيقة')}',
      };
    return error.problem?.title ?? 'تعذّر إكمال الطلب. حاول مجددًا.';
  }
  if (error is TimeoutException || error is http.ClientException) return 'تعذّر الاتصال. تحقق من الإنترنت وأعد المحاولة.';
  return 'تعذّر إكمال العملية. حاول مجددًا.';
}
