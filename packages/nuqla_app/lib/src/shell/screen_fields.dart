import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import '../shared/numbers.dart';

/// The text a person types, kept by slot name while the app runs, and the
/// native field drawn in the place and style of the original slot.
final class ScreenFields {
  ScreenFields({required bool Function() blocked}) : _blocked = blocked;

  final bool Function() _blocked;
  static final _latin = TextInputFormatter.withFunction((_, typed) => typed.copyWith(text: latinDigits(typed.text)));
  final _controllers = <String, TextEditingController>{};

  TextEditingController controller(String id) => _controllers.putIfAbsent(id, TextEditingController.new);

  /// Empties a field without creating it.
  void forget(String id) => _controllers[id]?.clear();

  Widget input(
    String key,
    Text original, {
    bool secret = false,
    TextInputType? keyboard,
    int? length,
    bool digits = false,
    String? hint,
    bool enabled = true,
    bool autofocus = false,
    ValueChanged<String>? onChanged,
    VoidCallback? onSearch,
  }) => TextField(
    key: ValueKey('design-field-$key'),
    controller: controller(key),
    enabled: enabled && !_blocked(),
    autofocus: autofocus,
    obscureText: secret,
    maxLines: 1,
    keyboardType: keyboard,
    textInputAction: onSearch == null ? TextInputAction.done : TextInputAction.search,
    // A phone number keeps its plus sign in front, on the side the design writes on.
    textDirection: keyboard == TextInputType.phone ? TextDirection.ltr : original.textDirection,
    textAlign: keyboard == TextInputType.phone ? TextAlign.right : original.textAlign ?? TextAlign.start,
    style: original.style,
    cursorHeight: 18,
    inputFormatters: [
      // An Arabic keyboard writes its own digits; the service reads 0 to 9.
      if (digits || keyboard == TextInputType.number || keyboard == TextInputType.phone) _latin,
      if (digits) FilteringTextInputFormatter.digitsOnly,
      if (length != null) LengthLimitingTextInputFormatter(length),
    ],
    decoration: InputDecoration.collapsed(
      hintText: hint ?? '',
      hintTextDirection: keyboard == TextInputType.phone ? TextDirection.ltr : original.textDirection,
      hintStyle: original.style?.copyWith(color: const Color(0xFF607586)),
    ),
    onChanged: onChanged,
    onSubmitted: onSearch == null ? null : (_) => onSearch(),
  );

  void dispose() {
    for (final controller in _controllers.values) {
      controller.dispose();
    }
  }
}
