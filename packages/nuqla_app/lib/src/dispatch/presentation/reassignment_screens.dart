import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../../trips/trip_history_controller.dart';
import '../trip_reassignment_controller.dart';
import '../../trips/trip_text.dart';

/// Offering a running trip to another captain on the original control 5.
final class ReassignmentScreens extends ScreenFeature {
  ReassignmentScreens(this.shell, this.trips, this.reassign);

  final ScreenShell shell;

  /// Null while trips are not read or reassigned here.
  final TripHistoryController? trips;
  final TripReassignmentController? reassign;

  bool eligible(Trip? trip) => reassign?.eligible(trip) == true;

  static const _rows = [
    Rect.fromLTWH(20, 132, 350, 65),
    Rect.fromLTWH(20, 208, 350, 65),
    Rect.fromLTWH(20, 284, 350, 65),
  ];
  static String _minutes(int seconds) => minutesText(wholeMinutes(seconds));

  @override
  Widget? value(String key, Text original) {
    if (key == 'control-reassign-reason') return _reason(original);
    return key.startsWith('control-reassign-') ? slotText(original, _text(key)) : null;
  }

  String _text(String key) {
    final r = reassign, t = r?.trip;
    if (key == 'control-reassign-reference') return t == null ? 'الرحلة غير متاحة' : 'الرحلة ${tripReference(t.referenceNumber)}';
    if (key == 'control-reassign-confirm') {
      return r?.busy == true
          ? 'جارٍ التحقق'
          : r?.unresolved == true
          ? 'إعادة المحاولة'
          : 'تأكيد إعادة التعيين';
    }
    final index = int.tryParse(key.split('-').last) ?? -1, rows = r?.rows ?? const <DispatchCandidate>[];
    final name = key.startsWith('control-reassign-name-');
    if (index < 0 || index >= rows.length) {
      if (!name || index != 0) return '';
      return r?.busy == true
          ? 'جارٍ البحث عن الكباتن'
          : r?.error != null
          ? 'تعذر تحميل الكباتن'
          : t == null
          ? 'إعادة التعيين غير متاحة'
          : 'لا يوجد كباتن مؤهلون الآن';
    }
    final row = rows[index];
    return name
        ? row.displayName
        : '${_minutes(row.pickupEtaSeconds)} • '
              '${row.rating?.toStringAsFixed(1) ?? 'بدون تقييم'} • متاح';
  }

  Widget _reason(Text original) {
    final r = reassign, code = r?.reasonCode;
    return PopupMenuButton<String>(
      key: const ValueKey('design-field-reassign-reason'),
      enabled: r?.canChoose == true,
      padding: EdgeInsets.zero,
      tooltip: 'سبب التدخل',
      onSelected: (value) {
        if (!shell.disposed) r?.chooseReason(value);
      },
      itemBuilder: (_) => [
        for (final e in (r?.reasons ?? const <String, String>{}).entries)
          PopupMenuItem<String>(value: e.key, child: Text(e.value)),
      ],
      child: slotText(original, code == null ? 'اختر السبب' : r!.reasons[code]!),
    );
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) {
    if (screen.number != 5) return shown;
    final r = reassign;
    return [
      for (final a in shown)
        if (a.target == null)
          a
        else if (r?.canSubmit == true)
          ScreenAction(a.id, _text('control-reassign-confirm'), a.rect, a.target),
      // The original candidate rows become selectable; nothing is drawn
      // except the registry's existing selection outline.
      if (r != null && r.canChoose)
        for (final (index, row) in r.rows.indexed)
          ScreenAction(
            'control-05-candidate-$index',
            r.captainId == row.captainId ? '${row.displayName}، محدد' : row.displayName,
            _rows[index],
            5,
            selection: 'candidate-${r.epoch}',
          ),
    ];
  }

  @override
  void enter(BuildContext context, int screen) {
    final r = reassign;
    if (screen != 5 || r == null) return;
    final selected = trips?.selected;
    selected != null && r.open(selected) ? unawaited(_load(context, r.load)) : r.close();
  }

  @override
  bool hasBelow(int screen) => screen == 5 && reassign?.hasNext == true;

  @override
  Future<bool> swipe(BuildContext c, int screen, double velocity) async {
    if (screen != 5) return false;
    final r = reassign;
    if (r != null && velocity.abs() >= 100 && shell.here(c)) await _load(c, velocity < 0 ? r.next : r.previous);
    return true;
  }

  @override
  Set<int>? get pressScreens => const {5};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if (screen != 5) return null;
    if (action.target == null) return false;
    final r = reassign;
    if (r == null) return true;
    if (action.selection == null) {
      await _submit(c);
      return true;
    }
    final index = int.tryParse(action.id.split('-').last) ?? -1;
    if (!r.canChoose || index < 0 || index >= r.rows.length || action.selection != 'candidate-${r.epoch}') return true;
    r.choose(r.rows[index]);
    return false;
  }

  Future<void> _load(BuildContext c, Future<void> Function() read) async {
    await read();
    final error = reassign?.error;
    if (error != null && shell.here(c)) shell.notice(c, error);
  }

  Future<void> _submit(BuildContext c) async {
    final r = reassign, h = trips;
    if (r == null || h == null || !r.canSubmit || !shell.here(c)) return;
    final result = await r.submit();
    if (!shell.here(c)) return;
    if (result != null) {
      shell.notice(c, 'أُرسل العرض إلى الكابتن البديل وبانتظار قبوله');
      Navigator.of(c).popUntil((route) => route.settings.name == '/screen/3' || route.isFirst);
      return;
    }
    shell.notice(c, r.error ?? 'تعذر إعادة التعيين');
    if (!r.needsRefresh) return;
    // A refusal means the trip or captain changed: show current facts only.
    final ok = await h.refreshSelected();
    if (!shell.here(c)) return;
    if (ok && h.selected != null && r.open(h.selected!)) {
      await _load(c, r.load);
    } else {
      r.close();
      if (ok) shell.notice(c, 'تغيّرت حالة الرحلة، ولم تعد إعادة تعيينها ممكنة');
    }
  }
}
