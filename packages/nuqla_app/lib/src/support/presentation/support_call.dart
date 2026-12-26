import 'package:flutter/material.dart';
import '../../shell/screen_shell.dart';

/// Shows how to reach the support, and calls it where [dial] can. [reason] says why it is needed.
Future<void> offerSupportCall(
  BuildContext c,
  ScreenShell shell, {
  String title = 'الاتصال بالدعم',
  String? reason,
  required String contact,
  String? phone,
  Future<bool> Function(String)? dial,
}) async {
  final call = await showDialog<bool>(
    context: c,
    builder: (d) => AlertDialog(
      title: Text(title),
      content: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          if (reason != null) Padding(padding: const EdgeInsets.only(bottom: 8), child: Text(reason)),
          SelectableText(contact, textDirection: TextDirection.ltr),
        ],
      ),
      actions: [
        TextButton(onPressed: () => Navigator.pop(d, false), child: const Text('إغلاق')),
        if (phone != null && dial != null)
          FilledButton(
            key: const ValueKey('support-call'),
            onPressed: () => Navigator.pop(d, true),
            child: const Text('اتصال'),
          ),
      ],
    ),
  );
  if (call == true && !await dial!(phone!) && c.mounted && shell.here(c)) {
    shell.notice(c, 'تعذر فتح الاتصال. اطلب الرقم $phone');
  }
}
