import 'package:flutter/widgets.dart';
import '../../shared/choice_sheet.dart';

/// Empty means approve, otherwise the reason for refusing.
Future<String?> choosePaymentDecision(BuildContext c, String title, String yes, Map<String, String> no) =>
    chooseFrom(c, title, [('', yes), for (final e in no.entries) (e.key, 'رفض • ${e.value}')]);
