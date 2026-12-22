import 'package:flutter/material.dart';
import 'numbers.dart';

/// Shows every changed value before anything is sent. Returns the chosen answer.
Future<String?> confirmChange(BuildContext context, String title, List<String> lines, List<(String, String)> answers,
        {String cancel = 'إلغاء'}) =>
    // A screen that closed while its work ran is never asked again: nothing was chosen.
    !context.mounted ? Future.value() : showDialog<String>(context: context, builder: (dialog) => Directionality(textDirection: TextDirection.rtl, child: AlertDialog(
      title: Text(title),
      content: SingleChildScrollView(child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.start,
        children: [for (final line in lines) Padding(padding: const EdgeInsets.only(bottom: 8), child: Text(line))])),
      actions: [
        TextButton(onPressed: () => Navigator.pop(dialog), child: Text(cancel)),
        for (final (value, label) in answers)
          TextButton(key: ValueKey('change-$value'), onPressed: () => Navigator.pop(dialog, value), child: Text(label)),
      ],
    )));

/// Asks for one number, with the [error] of an earlier attempt under it. The text is returned as typed; the caller validates it.
Future<String?> askForValue(BuildContext context, String title, String initial, {bool code = false, int length = 12, String? error}) {
  if (!context.mounted) return Future.value();
  var text = initial;
  return showDialog<String>(context: context, builder: (dialog) => Directionality(textDirection: TextDirection.rtl, child: AlertDialog(
    title: Text(title),
    content: TextFormField(key: const ValueKey('change-value'), initialValue: initial, autofocus: true, maxLength: code ? 6 : length,
      keyboardType: code ? TextInputType.number : const TextInputType.numberWithOptions(decimal: true), onChanged: (value) => text = value,
      decoration: InputDecoration(errorText: error, errorMaxLines: 2)),
    actions: [
      TextButton(onPressed: () => Navigator.pop(dialog), child: const Text('إلغاء')),
      TextButton(key: const ValueKey('change-next'), onPressed: () => Navigator.pop(dialog, latinDigits(text)), child: const Text('متابعة')),
    ],
  )));
}

/// Asks for a description, or for a [phone] number. The caller checks what was written.
Future<String?> askForText(BuildContext context, String title, String hint, {String action = 'إرسال', int length = 2000, String initial = '', bool phone = false}) {
  if (!context.mounted) return Future.value();
  var text = initial;
  return showDialog<String>(context: context, builder: (dialog) => Directionality(textDirection: TextDirection.rtl, child: AlertDialog(
    title: Text(title),
    content: TextFormField(key: const ValueKey('change-value'), initialValue: initial, autofocus: true, minLines: length > 200 ? 3 : 1, maxLines: length > 200 ? 6 : 1, maxLength: length,
      // The plus sign stays before the number.
      textDirection: phone ? TextDirection.ltr : null, keyboardType: phone ? TextInputType.phone : null,
      decoration: InputDecoration(hintText: hint, hintTextDirection: phone ? TextDirection.ltr : null), onChanged: (value) => text = value),
    actions: [
      TextButton(onPressed: () => Navigator.pop(dialog), child: const Text('إلغاء')),
      TextButton(key: const ValueKey('change-next'), onPressed: () => Navigator.pop(dialog, text), child: Text(action)),
    ],
  )));
}
