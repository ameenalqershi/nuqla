import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';

/// The parts of a whole list drawn over the rows of an original screen: rows
/// drawn as the original rows are, a search field, and what follows the last row.

/// One row and the space under it, as the original rows stand 76 apart.
const listRowExtent = 76.0;

/// A count in Arabic: one, two, three to ten, and eleven or more each take their own word.
String countText(int n, String one, String two, String few, String many) => switch (n) {
  1 => one,
  2 => two,
  >= 3 && <= 10 => '$n $few',
  _ => '$n $many',
};

/// A row as the screens draw it: the icon on its tile at the start, a title and a note, and the chevron.
class ListRowCard extends StatelessWidget {
  const ListRowCard({super.key, required this.icon, required this.title, required this.note, required this.onTap});
  final IconData? icon;
  final String title, note;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final glass = Glass.of(context);
    return Semantics(
      button: true,
      label: '$title، $note',
      excludeSemantics: true,
      child: DecoratedBox(
        decoration: GlassBox(glass, radius: 20),
        child: Material(
          type: MaterialType.transparency,
          child: InkWell(
            borderRadius: BorderRadius.circular(20),
            onTap: onTap,
            child: SizedBox(
              height: 65,
              child: Padding(
                padding: const EdgeInsets.fromLTRB(14, 0, 13, 0),
                child: Row(
                  textDirection: TextDirection.rtl,
                  children: [
                    Container(
                      width: 40,
                      height: 40,
                      decoration: GlassBox(glass, kind: GlassKind.tint, radius: 14),
                      child: Icon(icon, color: glass.accent, size: 21),
                    ),
                    const SizedBox(width: 12),
                    Expanded(
                      child: Column(
                        mainAxisAlignment: MainAxisAlignment.center,
                        crossAxisAlignment: CrossAxisAlignment.stretch,
                        children: [
                          Text(
                            title,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: glass.words(15.5, strong: true),
                          ),
                          Text(
                            note,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: glass.words(12.3, color: glass.quiet),
                          ),
                        ],
                      ),
                    ),
                    const SizedBox(width: 8),
                    Icon(Icons.chevron_left_rounded, color: glass.faint, size: 21),
                  ],
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}

/// The search field above a list, with a button that empties it.
class ListSearchField extends StatelessWidget {
  const ListSearchField({
    super.key,
    required this.fieldKey,
    required this.controller,
    required this.hint,
    required this.onChanged,
    required this.onSubmitted,
    required this.onClear,
  });
  final String fieldKey;
  final TextEditingController controller;
  final String hint;
  final ValueChanged<String> onChanged, onSubmitted;
  final VoidCallback onClear;

  @override
  Widget build(BuildContext context) {
    final glass = Glass.of(context);
    return Container(
      decoration: GlassBox(glass, kind: GlassKind.field, radius: 17),
      child: TextField(
        key: ValueKey(fieldKey),
        controller: controller,
        onChanged: onChanged,
        onSubmitted: onSubmitted,
        textInputAction: TextInputAction.search,
        maxLength: 80,
        style: glass.words(14.5),
        decoration: InputDecoration(
          counterText: '',
          filled: false,
          border: InputBorder.none,
          contentPadding: const EdgeInsets.symmetric(vertical: 16),
          hintText: hint,
          hintStyle: glass.words(13, color: glass.quiet),
          prefixIcon: Icon(Icons.search_rounded, color: glass.quiet, size: 22),
          suffixIcon: controller.text.isEmpty
              ? null
              : IconButton(
                  key: ValueKey('$fieldKey-clear'),
                  tooltip: 'مسح البحث',
                  icon: Icon(Icons.close_rounded, color: glass.quiet, size: 20),
                  onPressed: onClear,
                ),
        ),
      ),
    );
  }
}

/// A message in place of rows, or after them, with the one thing to do about it.
class ListMessage extends StatelessWidget {
  const ListMessage({super.key, required this.prefix, required this.text, this.detail, this.action});
  final String prefix, text;
  final String? detail;
  final (String, VoidCallback)? action;

  @override
  Widget build(BuildContext context) {
    final glass = Glass.of(context);
    return Container(
      margin: const EdgeInsets.only(top: 4),
      padding: const EdgeInsets.fromLTRB(16, 18, 16, 14),
      decoration: GlassBox(glass),
      child: Column(
        children: [
          Text(
            text,
            key: ValueKey('$prefix-message'),
            textAlign: TextAlign.center,
            style: glass.words(15, strong: true),
          ),
          if (detail != null)
            Padding(
              padding: const EdgeInsets.only(top: 6),
              child: Text(
                detail!,
                textAlign: TextAlign.center,
                style: glass.words(12.5, color: glass.quiet),
              ),
            ),
          if (action != null)
            TextButton(
              key: ValueKey('$prefix-message-action'),
              onPressed: action!.$2,
              child: Text(action!.$1, style: glass.words(14, strong: true, color: glass.accent)),
            ),
        ],
      ),
    );
  }
}

/// The next rows on their way.
class ListSpinner extends StatelessWidget {
  const ListSpinner({super.key});

  @override
  Widget build(BuildContext context) => const Padding(
    padding: EdgeInsets.symmetric(vertical: 18),
    child: Center(child: SizedBox(width: 26, height: 26, child: CircularProgressIndicator(strokeWidth: 2.6))),
  );
}

/// The line under the last row: nothing more to read.
class ListEndLine extends StatelessWidget {
  const ListEndLine({super.key, required this.text});
  final String text;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.symmetric(vertical: 14),
    child: Text(
      text,
      textAlign: TextAlign.center,
      style: Glass.of(context).words(12.5, color: Glass.of(context).quiet),
    ),
  );
}
