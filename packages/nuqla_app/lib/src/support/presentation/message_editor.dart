import 'package:flutter/material.dart';

/// The design draws a one-line box; longer text is written here.
class MessageEditor extends StatefulWidget {
  const MessageEditor(this.initial, {super.key});
  final String initial;
  @override
  State<MessageEditor> createState() => _EditorState();
}

class _EditorState extends State<MessageEditor> {
  late final _text = TextEditingController(text: widget.initial);
  @override
  void dispose() {
    _text.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Directionality(
    textDirection: TextDirection.rtl,
    child: AlertDialog(
      scrollable: true,
      content: TextField(
        key: const ValueKey('support-message-text'),
        controller: _text,
        autofocus: true,
        minLines: 4,
        maxLines: 8,
        maxLength: 2000,
        decoration: const InputDecoration(hintText: 'اكتب التفاصيل'),
      ),
      actions: [
        TextButton(onPressed: () => Navigator.pop(context), child: const Text('إلغاء')),
        FilledButton(
          key: const ValueKey('support-message-save'),
          onPressed: () => Navigator.pop(context, _text.text.trim()),
          child: const Text('تم'),
        ),
      ],
    ),
  );
}
