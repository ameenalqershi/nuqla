import 'package:flutter/material.dart';

/// Asks for one of [options] from the bottom of the screen; null when nothing was chosen.
Future<T?> chooseFrom<T>(BuildContext c, String title, List<(T, String)> options) => !c.mounted ? Future.value() : showModalBottomSheet<T>(
  context: c,
  builder: (sheet) => Directionality(
    textDirection: TextDirection.rtl,
    child: SafeArea(
      child: ListView(
        shrinkWrap: true,
        children: [
          ListTile(
            title: Text(title, style: const TextStyle(fontWeight: FontWeight.bold)),
          ),
          for (final (value, label) in options) ListTile(title: Text(label), onTap: () => Navigator.pop(sheet, value)),
        ],
      ),
    ),
  ),
);
