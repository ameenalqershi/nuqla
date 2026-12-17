import 'package:flutter/material.dart';

/// Shows every changed value before anything is sent. Returns the chosen answer.
Future<String?> confirmPricing(BuildContext context, String title, List<String> lines, List<(String, String)> answers) =>
    showDialog<String>(context: context, builder: (dialog) => Directionality(textDirection: TextDirection.rtl, child: AlertDialog(
      title: Text(title),
      content: SingleChildScrollView(child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.start,
        children: [for (final line in lines) Padding(padding: const EdgeInsets.only(bottom: 8), child: Text(line))])),
      actions: [
        TextButton(onPressed: () => Navigator.pop(dialog), child: const Text('إلغاء')),
        for (final (value, label) in answers)
          TextButton(key: ValueKey('pricing-$value'), onPressed: () => Navigator.pop(dialog, value), child: Text(label)),
      ],
    )));
