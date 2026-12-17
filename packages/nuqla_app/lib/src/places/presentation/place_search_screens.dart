import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../geography/application/location_search_controller.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../application/place_draft.dart';

/// Looking for an address on the original rider 3, and its results on 29 and 51.
final class PlaceSearchScreens extends ScreenFeature {
  PlaceSearchScreens(this.shell, this.locations, this.draft, {this.onTyping, this.onDestination});

  final ScreenShell shell;
  final LocationSearchController locations;
  final PlaceDraft draft;

  /// Offers priced for an earlier destination end when another one is typed.
  final VoidCallback? onTyping;

  /// Prices a trip to the chosen place; null while booking is switched off.
  final Future<void> Function(BuildContext, Address)? onDestination;

  int _offset = 0;
  VoidCallback? _submit;

  Address? _result(int row) => _offset + row < locations.items.length ? locations.items[_offset + row] : null;

  @override
  Widget? value(String key, Text original) {
    if (key == 'query') {
      return shell.input(
        key,
        original,
        hint: original.data,
        length: 200,
        onChanged: onTyping == null
            ? null
            : (value) {
                onTyping!();
                locations.queryChanged(value);
              },
        onSearch: () => _submit?.call(),
      );
    }
    final title = key.startsWith('result-title-');
    if (!title && !key.startsWith('result-address-')) return null;
    final place = _result(int.parse(key.split('-').last));
    return slotText(original, (title ? place?.label : place?.formattedAddress) ?? '—');
  }

  /// The real editable Figma text slot receives keyboard input.
  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => screen.number != 3
      ? shown
      : [
          for (final a in shown)
            if (a.target != 29) a,
          const ScreenAction('design-search-submit', 'بحث', Rect.fromLTWH(324, 110, 46, 57), 29),
        ];

  @override
  void enter(BuildContext context, int screen) {
    if (shell.auth.session != null && screen == 3) _submit = () => unawaited(_search(context));
  }

  @override
  Set<int>? get pressScreens => const {3, 29};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if (screen == 3 && action.target == 29) {
      await _search(c);
      return true;
    }
    if (screen != 29 || action.target != 4) return null;
    final selected = _result(((action.rect.top - 115) / 76).round());
    if (selected == null) return true;
    if (draft.active) {
      // Use provider-selected coordinates, never the static Figma map.
      draft.address = selected;
      shell.redraw();
      Navigator.of(c).popUntil((r) => r.settings.name == '/screen/${draft.editor}' || r.isFirst);
    } else if (onDestination != null) {
      await onDestination!(c, selected);
    } else {
      shell.notice(c, 'تم تحديد الوجهة، الحجز غير متاح بعد');
    }
    return true;
  }

  @override
  Future<bool> swipe(BuildContext c, int screen, double velocity) async {
    if (screen != 29) return false;
    if (velocity.abs() < 100) return true;
    if (velocity < 0) {
      if (_offset + 3 >= locations.items.length && locations.nextCursor != null) {
        await locations.search(shell.text('query'), more: true);
      }
      if (_offset + 3 < locations.items.length) _offset += 3;
    } else {
      _offset = (_offset - 3).clamp(0, locations.items.length);
    }
    shell.redraw();
    return true;
  }

  Future<void> _search(BuildContext c) async {
    if (!c.mounted || locations.busy) return;
    final query = shell.text('query');
    if (query.length < 2) {
      shell.notice(c, 'أدخل حرفين على الأقل للبحث');
      return;
    }
    final epoch = shell.epoch;
    FocusScope.of(c).unfocus();
    await locations.search(query);
    if (!(c.mounted && shell.live(c, epoch))) return;
    if (locations.error != null) {
      shell.notice(c, locations.error!);
      return;
    }
    _offset = 0;
    shell.redraw();
    shell.go(c, locations.items.isEmpty ? 51 : 29);
  }
}
