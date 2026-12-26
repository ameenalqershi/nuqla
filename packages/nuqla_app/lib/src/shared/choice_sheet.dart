import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';

/// Asks for one of [options] from the bottom of the screen; null when nothing was chosen.
Future<T?> chooseFrom<T>(BuildContext c, String title, List<(T, String)> options) => !c.mounted
    ? Future.value()
    : showModalBottomSheet<T>(
        context: c,
        builder: (sheet) => Directionality(
          textDirection: TextDirection.rtl,
          child: SafeArea(
            child: ListView(
              shrinkWrap: true,
              padding: const EdgeInsets.fromLTRB(8, 0, 8, 12),
              children: [
                ListTile(title: Text(title, style: Glass.of(sheet).title(17.5))),
                for (final (value, label) in options)
                  ListTile(
                    title: Text(label),
                    shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16)),
                    onTap: () => Navigator.pop(sheet, value),
                  ),
              ],
            ),
          ),
        ),
      );
