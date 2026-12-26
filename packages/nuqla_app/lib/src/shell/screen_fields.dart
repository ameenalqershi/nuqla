import 'package:flutter/material.dart';
import 'package:flutter/scheduler.dart';
import 'package:flutter/services.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../shared/numbers.dart';

/// The field that follows [key] in a form whose fields are [keys] from top to bottom.
String? keyAfter(String key, Iterable<String> keys) => keys.skipWhile((x) => x != key).skip(1).firstOrNull;

/// The text a person types, kept by slot name while the app runs, and the
/// native field drawn in the place and style of the original slot.
final class ScreenFields {
  ScreenFields({required bool Function() blocked}) : _blocked = blocked;

  final bool Function() _blocked;
  static final _latin = TextInputFormatter.withFunction((_, typed) => typed.copyWith(text: latinDigits(typed.text)));
  final _controllers = <String, TextEditingController>{};
  final _nodes = <String, FocusNode>{};
  final _revealed = <String>{};

  TextEditingController controller(String id) => _controllers.putIfAbsent(id, TextEditingController.new);

  /// Empties a field without creating it.
  void forget(String id) {
    _controllers[id]?.clear();
    _revealed.remove(id);
  }

  FocusNode node(String id) => _nodes.putIfAbsent(id, () => FocusNode(debugLabel: id));

  /// Puts the cursor in a field once the screen shows it as it is now.
  void focus(String id) {
    SchedulerBinding.instance.addPostFrameCallback((_) {
      final node = _nodes[id];
      if (node?.context != null) node!.requestFocus();
    });
    SchedulerBinding.instance.scheduleFrame();
  }

  /// True while a secret is shown as it was typed.
  bool revealed(String id) => _revealed.contains(id);
  void reveal(String id, {required bool shown}) => shown ? _revealed.add(id) : _revealed.remove(id);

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

    /// The field that Enter moves to.
    String? next,

    /// What Enter does in the last field of a form.
    VoidCallback? onDone,
    List<String>? autofill,
  }) => Builder(
    builder: (context) => TextField(
      key: ValueKey('design-field-$key'),
      controller: controller(key),
      focusNode: node(key),
      enabled: enabled && !_blocked(),
      autofocus: autofocus,
      obscureText: secret && !revealed(key),
      // A keyboard must not learn a password, shown or not.
      enableSuggestions: !secret,
      autocorrect: !secret,
      autofillHints: autofill,
      maxLines: 1,
      keyboardType: keyboard,
      textInputAction: onSearch != null
          ? TextInputAction.search
          : next != null
          ? TextInputAction.next
          : TextInputAction.done,
      // A phone number keeps its plus sign in front, on the side the design writes on.
      textDirection: keyboard == TextInputType.phone ? TextDirection.ltr : original.textDirection,
      textAlign: keyboard == TextInputType.phone ? TextAlign.right : original.textAlign ?? TextAlign.start,
      style: Glass.of(context).words(_size(original), strong: true),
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
        hintStyle: Glass.of(context).words(_size(original), color: Glass.of(context).quiet),
      ),
      onChanged: onChanged,
      onSubmitted: switch (onSearch ?? onDone) {
        final act? => (_) => act(),
        _ when next != null => (_) => focus(next),
        _ => null,
      },
    ),
  );

  /// The letters of the app stand wider than the ones of the design.
  static double _size(Text original) => (original.style?.fontSize ?? 18) * .9;

  void dispose() {
    for (final node in _nodes.values) {
      node.dispose();
    }
    for (final controller in _controllers.values) {
      controller.dispose();
    }
  }
}
