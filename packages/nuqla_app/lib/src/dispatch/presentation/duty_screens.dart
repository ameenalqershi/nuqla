import 'package:nuqla_app/src/shared/app_clock.dart';
import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../finance/captain_insight.dart';
import '../../shared/choice_sheet.dart';
import '../../shared/yemen_time.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../../trips/trip_text.dart';
import 'captain_shift.dart';

/// Going online, offline and on a break on the original captain 1, 21, 43 and 47.
final class DutyScreens extends ScreenFeature {
  DutyScreens(this.shell, this._shift, {this.insight});

  final ScreenShell shell;
  final CaptainShift _shift;

  /// Today's money and hours; null while they are not read.
  final CaptainInsight? insight;

  static const _breakLengths = [10, 15, 30, 45, 60, 90, 120];
  int _breakMinutes = 15;
  bool _breakAutomatic = false;
  Timer? _breakTimer;

  @override
  Widget? value(String key, Text original) {
    if (key == 'break-status') {
      return Text(
        _shift.duty == null ? 'غير متاح' : _breakText(key),
        style: original.style,
        textAlign: original.textAlign,
        textDirection: TextDirection.rtl,
        maxLines: 2,
      );
    }
    if (key.startsWith('break-')) return slotText(original, _breakText(key));
    return key.startsWith('duty-') ? slotText(original, _dutyText(key)) : null;
  }

  String _breakText(String key) {
    if (key == 'break-minutes') return minutesText(_breakMinutes);
    if (key == 'break-resume') return _breakAutomatic ? 'تلقائي' : 'يدوي';
    final data = _shift.duty?.data, until = data?.breakUntil;
    if (data == null) return _shift.duty?.busy == true ? 'جارٍ التحقق من حالتك' : 'تعذر التحقق من حالة الاستراحة';
    if (until == null) return 'أنت لست في استراحة الآن';
    final automatic = data.resumeMode == 'automatic';
    if (!until.isAfter(appClock.now()))
      return automatic
          ? 'انتهت المدة، جارٍ إعادتك لاستقبال الطلبات.'
          : 'انتهت المدة. اضغط استئناف العمل لاستقبال الطلبات.';
    return 'استقبال الطلبات متوقف حتى ${yemenClock(until)}، ${automatic ? 'ثم تعود للعمل تلقائيًا.' : 'ثم اضغط استئناف العمل.'}';
  }

  String _dutyText(String key) {
    final data = _shift.duty?.data;
    return switch (key) {
      'duty-status' => switch (data?.availability) {
        'online' => 'متاح الآن',
        'offline' => 'غير متصل',
        'busy' => 'مشغول',
        'break' => 'استراحة',
        _ => 'الحالة غير متاحة',
      },
      'duty-description' =>
        _shift.gps?.error != null
            ? _shift.gps!.error!
            : data == null
            ? 'تعذر التحقق من حالة الكابتن'
            : captainNotApproved(data.status) != null && data.availability != 'online'
            ? switch (data.status) { 'pending' when _shift.needsNewCopy => 'ارفع نسخة سارية من وثيقتك', 'pending' => 'الحساب قيد المراجعة', 'rejected' => 'الحساب غير معتمد', _ => 'الحساب موقوف' }
            : data.availability == 'online'
            ? 'أنت متصل'
            : data.availability == 'busy'
            ? 'لديك رحلة جارية'
            : 'لن تصلك طلبات حتى تبدأ العمل',
      'duty-offers' =>
        _shift.gps != null && !_shift.gps!.fresh
            ? 'تحقق من الموقع لاستقبال الطلبات'
            : _shift.dispatch == null
            ? 'عروض الرحلات غير متاحة بعد'
            : data?.homeward != null
            ? 'وضع العودة حتى ${yemenClock(data!.homeward!.until)}'
            : 'اضغط للتحقق من العروض',
      'duty-map' => 'خريطة غير حية',
      'duty-earnings' || 'duty-performance' when insight != null => insight!.today(key),
      'duty-shift' => insight?.shiftText() ?? 'غير متاح',
      _ => '—',
    };
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => _shift.duty == null || screen.number != 47
      ? shown
      : [
          ...shown,
          const ScreenAction('break-minutes', 'المدة', Rect.fromLTWH(20, 126, 350, 75), 47),
          const ScreenAction('break-resume', 'استئناف العمل', Rect.fromLTWH(20, 217, 350, 75), 47),
        ];

  @override
  Future<void>? refresh(BuildContext context, int screen) {
    if (!const [1, 21].contains(screen) || _shift.duty == null || _shift.changing) return null;
    if (_shift.recovery.running || _shift.trackedTrip != null || _shift.unresolved) return null;
    return _shift.loadDuty(context, screen);
  }

  @override
  void enter(BuildContext context, int screen) {
    if (_shift.duty != null && screen == 43) _watchBreak(context);
    if (const [1, 21, 53].contains(screen) && _shift.recovery.required()) {
      unawaited(_recover(context, screen));
    } else if (_shift.duty != null && const [1, 21, 43].contains(screen)) {
      final confirmed = _shift.confirmedEntry == screen && _shift.duty!.data != null;
      _shift.confirmedEntry = null;
      if (!confirmed) unawaited(_shift.loadDuty(context, screen));
    }
  }

  Future<void> _recover(BuildContext c, int screen) async {
    final clear = await _shift.recovery.clear(c);
    if (clear && shell.here(c) && screen != 53) await _shift.loadDuty(c, screen);
  }

  /// While the break screen is in front, notices that the break ended or the server resumed work.
  void _watchBreak(BuildContext c) {
    _breakTimer?.cancel();
    _breakTimer = Timer.periodic(const Duration(seconds: 15), (timer) {
      if (!c.mounted) {
        timer.cancel();
        return;
      }
      if (!shell.here(c) || _shift.changing) return;
      final until = _shift.duty?.data?.breakUntil;
      if (until == null || !until.isAfter(appClock.now())) unawaited(_shift.loadDuty(c, 43));
    });
  }

  @override
  Set<int>? get pressScreens => const {1, 21, 43, 47};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final duty = _shift.duty, dispatch = _shift.dispatch, t = action.target;
    if (duty == null) return null;
    if (const [1, 21].contains(screen) &&
        const [1, 21].contains(t) &&
        (dispatch?.unresolved == true || dispatch?.trip != null)) {
      shell.notice(c, 'تحقق من الرحلة الحالية أولاً');
      return true;
    }
    switch ((screen, t)) {
      case (21, 47):
        if (duty.data?.availability != 'break') return false;
        shell.go(c, 43);
      case (1, 21):
        await _shift.setOnline(c, false);
      case (21, 1) || (43, 1):
        await _shift.setOnline(c, true);
      case (47, != null):
        await _breakAction(c, action.id);
      case (1, 8) || (21, 8):
        return false;
      default:
        return null;
    }
    return true;
  }

  Future<void> _breakAction(BuildContext c, String id) async {
    if (_shift.dispatch?.trip != null || _shift.dispatch?.unresolved == true) {
      shell.notice(c, 'تحقق من الرحلة الحالية أولاً');
      return;
    }
    if (_shift.duty!.busy || _shift.changing) return;
    switch (id) {
      case 'break-minutes':
        final minutes = await chooseFrom<int>(c, 'مدة الاستراحة', [for (final m in _breakLengths) (m, minutesText(m))]);
        if (minutes == null || shell.disposed) return;
        _breakMinutes = minutes;
        shell.redraw();
      case 'break-resume':
        final automatic = await chooseFrom<bool>(c, 'استئناف العمل', const [
          (false, 'يدوي — أعود عندما أضغط استئناف العمل'),
          (true, 'تلقائي — أعود عند انتهاء المدة، ويبقى الموقع مفعلًا'),
        ]);
        if (automatic == null || shell.disposed) return;
        _breakAutomatic = automatic;
        shell.redraw();
      default:
        await _startBreak(c);
    }
  }

  /// An automatic return needs the captain's location, as any work does; a manual one does not.
  Future<void> _startBreak(BuildContext c) async {
    final length = Duration(minutes: _breakMinutes), automatic = _breakAutomatic;
    await _shift.changeDuty(
      c,
      (duty) => duty.startBreak(length, automatic: automatic),
      needsLocation: automatic,
      entry: 43,
    );
    if (c.mounted && shell.here(c) && _shift.duty?.data?.availability != 'break') await _shift.loadDuty(c, 47);
  }

  @override
  void dispose() => _breakTimer?.cancel();
}
