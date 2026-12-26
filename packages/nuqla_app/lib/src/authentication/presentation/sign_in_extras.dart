import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/app_clock.dart';

/// Shows or hides what was typed in a password field.
class RevealButton extends StatelessWidget {
  const RevealButton({super.key, required this.shown, required this.onChanged});
  final bool shown;
  final ValueChanged<bool> onChanged;

  @override
  Widget build(BuildContext context) => IconButton(
    tooltip: shown ? 'إخفاء كلمة المرور' : 'إظهار كلمة المرور',
    onPressed: () => onChanged(!shown),
    icon: Icon(
      shown ? Icons.visibility_off_outlined : Icons.visibility_outlined,
      size: 22,
      color: Glass.of(context).accent,
    ),
  );
}

/// A field like the drawn ones, for a step that the design has no drawing for.
class ExtraField extends StatelessWidget {
  const ExtraField({super.key, required this.label, required this.note, required this.field});
  final String label, note;
  final Widget Function(Text original) field;

  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.stretch,
    textDirection: TextDirection.rtl,
    children: [
      Container(
        height: 75,
        padding: const EdgeInsets.fromLTRB(17, 17, 17, 0),
        decoration: GlassBox(Glass.of(context), kind: GlassKind.field, radius: 17),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            SizedBox(
              height: 22,
              child: Text(
                label,
                textDirection: TextDirection.rtl,
                style: Glass.of(context).words(13, color: Glass.of(context).quiet),
              ),
            ),
            SizedBox(
              height: 22,
              child: field(
                const Text(
                  '',
                  textDirection: TextDirection.ltr,
                  textAlign: TextAlign.right,
                  style: TextStyle(fontSize: 18),
                ),
              ),
            ),
          ],
        ),
      ),
      Padding(padding: const EdgeInsets.fromLTRB(6, 10, 6, 0), child: _Note(note)),
    ],
  );
}

class _Note extends StatelessWidget {
  const _Note(this.text);
  final String text;

  @override
  Widget build(BuildContext context) => Text(
    text,
    textDirection: TextDirection.rtl,
    style: Glass.of(context).words(13, color: Glass.of(context).quiet),
  );
}

/// Where the code went, and a way to ask for another once the wait is over.
class CodeSent extends StatefulWidget {
  const CodeSent({super.key, required this.note, required this.resendAfter, required this.onResend});
  final String note;
  final DateTime resendAfter;
  final VoidCallback onResend;

  @override
  State<CodeSent> createState() => _CodeSentState();
}

class _CodeSentState extends State<CodeSent> {
  Timer? _tick;

  int get _left => (widget.resendAfter.difference(appClock.now()).inMilliseconds / 1000).ceil();

  @override
  void initState() {
    super.initState();
    _tick = Timer.periodic(const Duration(seconds: 1), (_) => setState(() {}));
  }

  @override
  void dispose() {
    _tick?.cancel();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final left = _left;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      textDirection: TextDirection.rtl,
      children: [
        Padding(padding: const EdgeInsets.symmetric(horizontal: 6), child: _Note(widget.note)),
        TextButton(
          key: const ValueKey('resend-code'),
          style: TextButton.styleFrom(
            padding: const EdgeInsets.symmetric(horizontal: 6),
            minimumSize: const Size(48, 48),
            disabledForegroundColor: Glass.of(context).quiet,
          ),
          onPressed: left > 0 ? null : widget.onResend,
          child: Text(
            left > 0 ? 'إعادة إرسال الرمز بعد ${left ~/ 60}:${'${left % 60}'.padLeft(2, '0')}' : 'إعادة إرسال الرمز',
            textDirection: TextDirection.rtl,
          ),
        ),
      ],
    );
  }
}
