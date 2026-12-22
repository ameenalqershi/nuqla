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
  PlaceSearchScreens(this.shell, this.locations, this.draft, {this.onTyping, this.onDestination, this.onMap});

  final ScreenShell shell;
  final LocationSearchController locations;
  final PlaceDraft draft;

  /// Offers priced for an earlier destination end when another one is typed.
  final VoidCallback? onTyping;

  /// Prices a trip to the chosen place; null while booking is switched off.
  final Future<void> Function(BuildContext, Address)? onDestination;

  /// Opens the map to choose the place there; null while this phone's location is not used.
  final Future<void> Function(BuildContext, Future<void> Function(BuildContext, Address))? onMap;

  int _offset = 0;
  VoidCallback? _submit;

  /// The last two places chosen since the app opened. They are never stored.
  final _recent = <Address>[];
  static const _recentRows = {'rider-03-local-6-4-20-538': 0, 'rider-03-local-7-4-20-614': 1};
  Address? _recentAt(int row) => row < _recent.length ? _recent[row] : null;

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
    if (key.startsWith('recent-')) {
      final place = _recentAt(int.parse(key.split('-').last)), address = key.startsWith('recent-address-');
      if (place == null) return address || _recent.isNotEmpty || !key.endsWith('0') ? slotText(original, '') : null;
      return slotText(original, address ? place.formattedAddress : place.label);
    }
    final title = key.startsWith('result-title-');
    if (!title && !key.startsWith('result-address-')) return null;
    final place = _result(int.parse(key.split('-').last));
    return slotText(original, (title ? place?.label : place?.formattedAddress) ?? '');
  }

  /// The real editable Figma text slot receives keyboard input.
  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => switch (screen.number) {
    3 => [
      for (final a in shown)
        if (_recentRows[a.id] case final row?)
          ?_named(a, _recentAt(row))
        else if (a.target != 29)
          a,
      const ScreenAction('design-search-submit', 'بحث', Rect.fromLTWH(324, 110, 46, 57), 29),
    ],
    29 => [
      for (final a in shown)
        if (a.target == 4) ?_named(a, _result(_resultRow(a))) else a,
    ],
    _ => shown,
  };

  /// A row is pressed, and read aloud, only as the place it shows.
  static ScreenAction? _named(ScreenAction a, Address? place) =>
      place == null ? null : ScreenAction(a.id, place.label, a.rect, a.target, visible: a.visible);

  static int _resultRow(ScreenAction a) => ((a.rect.top - 115) / 76).round();

  @override
  void enter(BuildContext context, int screen) {
    if (shell.auth.session != null && screen == 3) _submit = () => unawaited(_search(context));
  }

  @override
  Set<int>? get pressScreens => const {3, 29, 51};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if (screen == 3 && action.target == 29) {
      await _search(c);
      return true;
    }
    if (screen == 51) {
      if (action.target != 20 || onMap == null) return null;
      await onMap!(c, _choose);
      return true;
    }
    final recent = screen == 3 ? _recentRows[action.id] : null;
    if (recent == null && (screen != 29 || action.target != 4)) return null;
    final selected = recent != null ? _recentAt(recent) : _result(_resultRow(action));
    if (selected != null) await _choose(c, selected);
    return true;
  }

  Future<void> _choose(BuildContext c, Address selected) async {
    _recent
      ..removeWhere((x) => x.id == selected.id)
      ..insert(0, selected);
    if (_recent.length > 2) _recent.removeLast();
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
  }

  @override
  bool hasBelow(int screen) => 
      screen == 29 && (_offset + 3 < locations.items.length || locations.nextCursor != null);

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
