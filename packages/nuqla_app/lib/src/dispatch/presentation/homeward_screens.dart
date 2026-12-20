import 'package:nuqla_app/src/shared/app_clock.dart';
import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../geography/application/location_search_controller.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/choice_sheet.dart';
import '../../shared/yemen_time.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../../fleet/application/captain_duty_controller.dart';
import 'captain_shift.dart';

/// Only trips towards home, on the original captain 29.
final class HomewardScreens extends ScreenFeature {
  HomewardScreens(this.shell, this.shift, this.duty, this.locations);

  final ScreenShell shell;
  final CaptainShift shift;
  final CaptainDutyController duty;
  final LocationSearchController locations;

  (String, GeoPoint)? _home;
  int _homeHours = 2;

  @override
  Widget? value(String key, Text original) {
    if (!key.startsWith('homeward-')) return null;
    final active = duty.data?.homeward;
    return slotText(original, switch (key) {
      'homeward-place' => _home?.$1 ?? (active != null ? 'الوجهة المحددة' : 'اختر وجهتك'),
      'homeward-until' =>
        active != null
            ? 'حتى ${yemenClock(active.until)}'
            : 'حتى ${yemenClock(appClock.now().add(Duration(hours: _homeHours)))}',
      'homeward-button' => active != null ? 'إيقاف وضع العودة' : 'تفعيل وضع العودة',
      _ => '—',
    });
  }

  static String _hoursText(int h) => h == 1
      ? 'ساعة واحدة'
      : h == 2
      ? 'ساعتان'
      : '$h ساعات';

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => screen.number != 29
      ? shown
      : [
          ...shown,
          const ScreenAction('homeward-place', 'الوجهة', Rect.fromLTWH(20, 125, 350, 75), 29),
          const ScreenAction('homeward-until', 'الوقت', Rect.fromLTWH(20, 216, 350, 75), 29),
        ];

  @override
  void enter(BuildContext context, int screen) {
    if (screen == 29 && duty.data == null) unawaited(duty.load());
  }

  @override
  Set<int>? get pressScreens => const {29, 53};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if (action.target == null) return null;
    if (screen == 53 && action.target == 29) return false;
    if (screen != 29) return null;
    if (duty.busy || locations.busy || shift.changing) return true;
    final active = duty.data?.homeward != null;
    if (action.id == 'homeward-place' || action.id == 'homeward-until') {
      if (active) {
        shell.notice(c, 'أوقف وضع العودة أولًا لتغيير الوجهة أو الوقت');
      } else if (action.id == 'homeward-until') {
        await _chooseTime(c);
      } else {
        await _choosePlace(c);
      }
    } else if (!active && _home == null) {
      shell.notice(c, 'اختر وجهتك أولًا');
    } else {
      await _toggle(c, active);
    }
    return true;
  }

  Future<void> _chooseTime(BuildContext c) async {
    final hours = await chooseFrom(c, 'مدة وضع العودة', [
      for (final h in const [1, 2, 3, 4, 6, 8]) (h, _hoursText(h)),
    ]);
    if (hours == null) return;
    _homeHours = hours;
    shell.redraw();
  }

  Future<void> _choosePlace(BuildContext c) async {
    final query = await askForText(c, 'إلى أين تعود؟', 'اسم الحي أو الشارع', action: 'بحث', length: 100);
    if (query == null || !shell.here(c)) return;
    if (query.trim().length < 2) {
      shell.notice(c, 'اكتب حرفين على الأقل');
      return;
    }
    await locations.search(query);
    if (!shell.here(c)) return;
    if (locations.items.isEmpty) {
      shell.notice(c, locations.error ?? 'لا توجد نتائج لهذا الاسم');
      return;
    }
    final place = await chooseFrom(c, 'اختر وجهتك', [
      for (final a in locations.items)
        (
          a,
          a.formattedAddress.isEmpty || a.formattedAddress == a.label ? a.label : '${a.label} • ${a.formattedAddress}',
        ),
    ]);
    locations.clear();
    if (place == null) return;
    _home = (place.label, place.point);
    shell.redraw();
  }

  Future<void> _toggle(BuildContext c, bool active) async {
    shift.changing = true;
    final gps = shift.gps;
    try {
      // Location updates change the version, so they wait until this is stored.
      await gps?.hold();
      final until = appClock.now().toUtc().add(Duration(hours: _homeHours));
      final done =
          await duty.load() &&
          duty.data!.availability == 'online' &&
          await duty.setHomeward(active ? null : HomewardMode(destination: _home!.$2, until: until, enabled: true));
      if (!shell.here(c)) return;
      if (!done) {
        shell.notice(c, duty.error ?? 'ابدأ العمل أولًا ثم فعّل وضع العودة');
        return;
      }
      shell.notice(c, active ? 'توقف وضع العودة، وستصلك كل الطلبات' : 'ستصلك الطلبات التي تقرّبك من وجهتك فقط');
      if (!active) shell.go(c, 1, replace: true);
    } finally {
      shift.changing = false;
      shift.syncLocation();
      gps?.release();
    }
  }
}
