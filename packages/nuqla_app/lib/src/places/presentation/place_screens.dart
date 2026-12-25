import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shell/row_icons.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../application/place_draft.dart';
import '../application/places_controller.dart';

/// Saved places on the original rider 2, 3 and 21, and their editors 14 to 16.
final class PlaceScreens extends ScreenFeature {
  PlaceScreens(this.shell, this.places, this.draft, {this.onDestination});

  final ScreenShell shell;
  final PlacesController places;
  final PlaceDraft draft;

  /// Prices the trip to a saved place. Null when this app books no trips.
  final Future<void> Function(BuildContext, Address)? onDestination;

  /// The list was opened to answer «where to», not to change the places.
  bool _choosing = false;
  bool _loaded = false;
  int _offset = 0;

  static const _editors = [14, 15, 16];

  SavedPlace? _saved(int row) => _offset + row < places.items.length ? places.items[_offset + row] : null;

  SavedPlace? _ofKind(String kind) => places.items.where((p) => p.kind == kind).firstOrNull;

  @override
  Widget? value(String key, Text original) {
    final row = int.tryParse(key.split('-').last) ?? 0;
    return switch (key) {
      'place-label' => shell.input(key, original, length: 100, hint: 'اسم المكان'),
      'place-address' => slotText(original, draft.address?.formattedAddress ?? 'اختر الموقع'),
      'home-address' => slotText(original, _ofKind('home')?.address.label ?? 'غير محفوظ'),
      'work-address' => slotText(original, _ofKind('work')?.address.label ?? 'غير محفوظ'),
      // A row with no place stays empty (with none at all, the original 47 opens instead).
      _ when key.startsWith('saved-title-') => slotText(original, _saved(row)?.label ?? ''),
      _ when key.startsWith('saved-address-') => slotText(original, _saved(row)?.address.formattedAddress ?? ''),
      _ => null,
    };
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => switch (screen.number) {
    14 ||
    15 ||
    16 => [...shown, const ScreenAction('design-select-address', 'اختر الموقع', Rect.fromLTWH(20, 216, 350, 70), 3)],
    // The original design has two saved-place rows and an add-place row.
    21 => [
      for (final a in shown)
        if (a.target != 14 && a.target != 15) a,
      for (var i = 0; i < 2; i++)
        if (_saved(i) case final place?)
          ScreenAction('design-saved-$i', place.label, Rect.fromLTWH(20, 115.0 + 76 * i, 350, 65), null),
    ],
    _ => shown,
  };

  @override
  void enter(BuildContext context, int screen) {
    if (shell.auth.session == null) return;
    if (screen == 21 || const [2, 3].contains(screen) && !_loaded) unawaited(_load(context));
  }

  @override
  bool longPress(BuildContext c, int screen, ScreenAction action) {
    if (screen != 21 || !action.id.startsWith('design-saved-')) return false;
    if (_saved(int.parse(action.id.split('-').last)) case final place?) unawaited(_delete(c, place));
    return true;
  }

  @override
  bool hasBelow(int screen) => screen == 21 && (_offset + 2 < places.items.length || places.nextCursor != null);

  @override
  Future<bool> swipe(BuildContext c, int screen, double velocity) async {
    if (screen != 21) return false;
    if (velocity.abs() < 100) return true;
    if (velocity < 0) {
      if (_offset + 2 >= places.items.length && places.nextCursor != null) await places.load(more: true);
      if (_offset + 2 < places.items.length) _offset += 2;
    } else {
      _offset = (_offset - 2).clamp(0, places.items.length);
    }
    shell.redraw();
    return true;
  }

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final t = action.target;
    if (t == 21) {
      _choosing = screen == 3;
      return null;
    }
    if (screen == 21 && action.id.startsWith('design-saved-')) {
      final place = _saved(int.parse(action.id.split('-').last));
      if (place != null && _choosing && draft.active)
        _useAddress(c, place.address);
      else if (place != null && _choosing && onDestination != null)
        await onDestination!(c, place.address);
      else if (place != null)
        _edit(c, switch (place.kind) {
          'home' => 14,
          'work' => 15,
          _ => 16,
        }, place, 'لحذف المكان اضغط عليه مطولًا في القائمة');
      return true;
    }
    if (_editors.contains(screen)) {
      if (t == null) {
        draft.clear();
        return false;
      }
      if (action.id == 'design-select-address') {
        shell.go(c, 3);
        return true;
      }
      if (t == 20) {
        await _save(c);
        return true;
      }
    }
    if (screen == 3 && draft.active) {
      if (t == null) return false;
      if (t == 14 || t == 15) {
        _useSaved(c, t == 14 ? 'home' : 'work');
        return true;
      }
    }
    if (!_editors.contains(t)) return null;
    // Home and work take the rider there; the list of saved places changes them.
    if ((screen == 2 || screen == 3) && t != 16 && onDestination != null) {
      await shell.whenIdle(places, () => places.busy);
      if (!c.mounted || !shell.here(c)) return true;
      if (_ofKind(t == 14 ? 'home' : 'work') case final place?) {
        await onDestination!(c, place.address);
        return true;
      }
    }
    _edit(c, t!, t == 16 ? null : _ofKind(t == 14 ? 'home' : 'work'));
    return true;
  }

  /// Gives the edited place the address of one that is already saved.
  void _useSaved(BuildContext c, String kind) {
    final place = _ofKind(kind);
    if (place == null) {
      shell.notice(c, 'لا يوجد عنوان محفوظ');
      return;
    }
    _useAddress(c, place.address);
  }

  void _useAddress(BuildContext c, Address address) {
    draft.address = address;
    shell.redraw();
    Navigator.of(c).popUntil((r) => r.settings.name == '/screen/${draft.editor}' || r.isFirst);
  }

  Future<void> _load(BuildContext c) async {
    final epoch = shell.epoch;
    await places.load();
    if (!(c.mounted && shell.live(c, epoch))) return;
    if (places.error != null) {
      shell.notice(c, places.error!);
      return;
    }
    _loaded = true;
    _offset = 0;
    shell.redraw();
    if (ModalRoute.of(c)?.settings.name == '/screen/21' && places.items.isEmpty) {
      shell.go(c, 47, replace: true);
    }
  }

  void _edit(BuildContext c, int screen, SavedPlace? previous, [String? hint]) {
    draft.previous = previous;
    draft.editor = screen;
    draft.kind =
        previous?.kind ??
        (screen == 14
            ? 'home'
            : screen == 15
            ? 'work'
            : 'other');
    draft.address = previous?.address;
    shell.field('place-label').text =
        previous?.label ??
        (screen == 14
            ? 'المنزل'
            : screen == 15
            ? 'العمل'
            : '');
    shell.field('query').clear();
    shell.redraw();
    shell.go(c, screen);
    if (hint != null) shell.notice(c, hint);
  }

  Future<void> _save(BuildContext c) async {
    if (places.busy) return;
    if (draft.address == null) {
      shell.notice(c, 'اختر موقع المكان ليُحفظ');
      shell.go(c, 3);
      return;
    }
    if (shell.text('place-label').isEmpty || draft.kind == null) {
      shell.notice(c, 'أدخل اسم المكان');
      return;
    }
    final before = draft.previous;
    if (before != null && before.label == shell.text('place-label') && _same(before.address, draft.address!)) {
      shell.notice(c, 'لم تتغير أي قيمة');
      return;
    }
    final epoch = shell.epoch;
    final ok = await places.save(
      SavePlace(label: shell.text('place-label'), kind: draft.kind!, address: draft.address!),
      previous: draft.previous,
    );
    if (!(c.mounted && shell.live(c, epoch))) return;
    if (!ok) {
      shell.notice(c, places.error ?? 'تعذر حفظ المكان');
      return;
    }
    draft.clear();
    shell.notice(c, 'تم حفظ المكان');
    shell.go(c, 21, replace: true);
  }

  static bool _same(Address a, Address b) =>
      a.id == b.id && a.point.latitude == b.point.latitude && a.point.longitude == b.point.longitude;

  @override
  IconData? rowIcon(String key) => !key.startsWith('saved-icon-')
      ? null
      : switch (_saved(rowOf(key))?.kind) {
          'home' => Icons.home_outlined,
          'work' => Icons.work_outline,
          _ => Icons.location_on_outlined,
        };

  Future<void> _delete(BuildContext c, SavedPlace p) async {
    final yes = await showDialog<bool>(
      context: c,
      builder: (ctx) => AlertDialog(
        title: const Text('حذف المكان؟'),
        content: Text(p.label),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text('إلغاء')),
          TextButton(onPressed: () => Navigator.pop(ctx, true), child: const Text('حذف')),
        ],
      ),
    );
    if (!c.mounted || yes != true) return;
    final epoch = shell.epoch;
    if (await places.delete(p) && (c.mounted && shell.live(c, epoch))) {
      _offset = 0;
      shell.redraw();
      if (places.items.isEmpty) shell.go(c, 47, replace: true);
    } else if ((c.mounted && shell.live(c, epoch))) {
      shell.notice(c, places.error ?? 'تعذر الحذف');
    }
  }
}
