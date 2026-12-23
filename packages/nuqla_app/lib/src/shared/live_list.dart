import 'package:flutter/material.dart';

/// The parts of a whole list drawn over the rows of an original screen: rows
/// drawn as the original rows are, a search field, and what follows the last row.

const listInk = Color(0xFF0B1B3B), listMuted = Color(0xFF607586), listLine = Color(0xFFE0E9ED);
const listTeal = Color(0xFF00B59E), listDark = Color(0xFF006F79), listMint = Color(0xFFE6FAF7);
const listPage = Color(0xFFF4F8FA);
const _shadow = BoxShadow(color: Color(0x140A263D), blurRadius: 12, offset: Offset(0, 4));

/// One row and the space under it, as the original rows stand 76 apart.
const listRowExtent = 76.0;

/// A count in Arabic: one, two, three to ten, and eleven or more each take their own word.
String countText(int n, String one, String two, String few, String many) => switch (n) {
  1 => one,
  2 => two,
  >= 3 && <= 10 => '$n $few',
  _ => '$n $many',
};

/// The text of the original rows, in their fonts.
TextStyle listStyle(double size, FontWeight weight, Color color) => TextStyle(
  fontFamily: 'Tajawal',
  fontFamilyFallback: const ['NuqlaSymbols'],
  fontSize: size,
  fontWeight: weight,
  color: color,
  height: 1.22,
);

/// The white card of the original rows and fields.
BoxDecoration listCard(double radius) => BoxDecoration(
  color: Colors.white,
  borderRadius: BorderRadius.circular(radius),
  border: Border.all(width: .7, color: listLine),
  boxShadow: const [_shadow],
);

/// A row as the original draws it: the icon on mint at the start, a title and a note, and the chevron.
class ListRowCard extends StatelessWidget {
  const ListRowCard({super.key, required this.icon, required this.title, required this.note, required this.onTap});
  final IconData? icon;
  final String title, note;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) => Semantics(
    button: true,
    label: '$title، $note',
    excludeSemantics: true,
    child: InkWell(
      borderRadius: BorderRadius.circular(16),
      onTap: onTap,
      child: Container(
        height: 65,
        decoration: listCard(16),
        child: Stack(
          children: [
            Positioned(
              right: 12,
              top: 13.5,
              child: Container(
                width: 38,
                height: 38,
                decoration: BoxDecoration(color: listMint, borderRadius: BorderRadius.circular(12)),
                child: Icon(icon, color: listDark, size: 20),
              ),
            ),
            Positioned(
              left: 56,
              width: 234,
              top: 12,
              child: Text(
                title,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: listStyle(17, FontWeight.w700, listInk),
              ),
            ),
            Positioned(
              left: 56,
              width: 234,
              top: 35,
              child: Text(
                note,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: listStyle(12, FontWeight.w500, listMuted),
              ),
            ),
            const Positioned(left: 15, top: 23.5, child: Icon(Icons.chevron_left, color: listMuted, size: 18)),
          ],
        ),
      ),
    ),
  );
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
  Widget build(BuildContext context) => Container(
    decoration: listCard(14),
    child: TextField(
      key: ValueKey(fieldKey),
      controller: controller,
      onChanged: onChanged,
      onSubmitted: onSubmitted,
      textInputAction: TextInputAction.search,
      maxLength: 80,
      style: listStyle(15, FontWeight.w500, listInk),
      decoration: InputDecoration(
        counterText: '',
        border: InputBorder.none,
        contentPadding: const EdgeInsets.symmetric(vertical: 16),
        hintText: hint,
        hintStyle: listStyle(13, FontWeight.w500, listMuted),
        prefixIcon: const Icon(Icons.search, color: listMuted, size: 22),
        suffixIcon: controller.text.isEmpty
            ? null
            : IconButton(
                key: ValueKey('$fieldKey-clear'),
                tooltip: 'مسح البحث',
                icon: const Icon(Icons.close, color: listMuted, size: 20),
                onPressed: onClear,
              ),
      ),
    ),
  );
}

/// A message in place of rows, or after them, with the one thing to do about it.
class ListMessage extends StatelessWidget {
  const ListMessage({super.key, required this.prefix, required this.text, this.detail, this.action});
  final String prefix, text;
  final String? detail;
  final (String, VoidCallback)? action;

  @override
  Widget build(BuildContext context) => Container(
    margin: const EdgeInsets.only(top: 4),
    padding: const EdgeInsets.fromLTRB(16, 16, 16, 12),
    decoration: listCard(16),
    child: Column(
      children: [
        Text(
          text,
          key: ValueKey('$prefix-message'),
          textAlign: TextAlign.center,
          style: listStyle(15, FontWeight.w700, listInk),
        ),
        if (detail != null)
          Padding(
            padding: const EdgeInsets.only(top: 6),
            child: Text(detail!, textAlign: TextAlign.center, style: listStyle(12, FontWeight.w500, listMuted)),
          ),
        if (action != null)
          TextButton(
            key: ValueKey('$prefix-message-action'),
            onPressed: action!.$2,
            child: Text(action!.$1, style: listStyle(14, FontWeight.w700, listDark)),
          ),
      ],
    ),
  );
}

/// The next rows on their way.
class ListSpinner extends StatelessWidget {
  const ListSpinner({super.key});

  @override
  Widget build(BuildContext context) => const Padding(
    padding: EdgeInsets.symmetric(vertical: 18),
    child: Center(
      child: SizedBox(width: 26, height: 26, child: CircularProgressIndicator(strokeWidth: 2.6, color: listTeal)),
    ),
  );
}

/// The line under the last row: nothing more to read.
class ListEndLine extends StatelessWidget {
  const ListEndLine({super.key, required this.text});
  final String text;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.symmetric(vertical: 14),
    child: Text(text, textAlign: TextAlign.center, style: listStyle(12, FontWeight.w500, listMuted)),
  );
}
