import 'package:nuqla_app/src/shared/app_clock.dart';
import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../documents/document_picker.dart';
import '../../shared/person_details.dart';
import '../../shared/yemen_time.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../captain_joining_controller.dart';
import 'vehicle_details_sheet.dart';

/// A new captain's details, identity and vehicle on the original captain 23 to 25.
final class JoiningScreens extends ScreenFeature {
  JoiningScreens(this.shell, this.joining, this.picker);

  final ScreenShell shell;
  final CaptainJoiningController joining;
  final DocumentPicker picker;

  static const _screens = [23, 24, 25];
  static const _vehicleFields = [
    'captain-vehicle-make',
    'captain-vehicle-model',
    'captain-vehicle-plate',
    'captain-vehicle-year',
  ];

  @override
  Widget? value(String key, Text original) {
    if (key == 'account-vehicle') {
      final v = joining.captain?.vehicle;
      return slotText(original, v != null ? '${v.make} ${v.model}' : joining.captain != null ? 'لم تُسجَّل مركبة بعد' : '—');
    }
    if (!key.startsWith('captain-join-') && !key.startsWith('captain-vehicle-')) return null;
    final x = joining;
    if (shell.auth.session == null)
      return slotText(original, key == 'captain-join-submit' ? original.data! : 'غير متاح');
    final enabled = x.ready;
    String file(JoiningFile? f) => f == null ? 'إرفاق صورة' : 'تم الاختيار • حتى ${dateText(f.expiresAt)}';
    return switch (key) {
      'captain-join-name' => shell.input(key, original, length: 100, enabled: enabled, hint: 'اكتب اسمك كما في الهوية'),
      'captain-join-phone' => slotText(original, x.captain?.phone ?? '—'),
      'captain-join-city' => slotText(original, x.city?.name ?? (x.busy ? 'جارٍ التحميل' : 'اختر المدينة')),
      'captain-join-number' => shell.input(
        key,
        original,
        length: 14,
        digits: true,
        enabled: enabled,
        hint: 'كما في الهوية',
        keyboard: TextInputType.number,
      ),
      'captain-join-identity' => slotText(original, file(x.identity)),
      'captain-join-license' => slotText(original, file(x.license)),
      'captain-join-submit' => slotText(original, x.busy ? 'جارٍ الرفع والفحص' : original.data!),
      'captain-vehicle-year' => shell.input(
        key,
        original,
        length: 4,
        digits: true,
        enabled: enabled,
        hint: 'مثل 2015',
        keyboard: TextInputType.number,
      ),
      _ => shell.input(
        key,
        original,
        length: key == 'captain-vehicle-plate' ? 64 : 100,
        next: _vehicleFields[_vehicleFields.indexOf(key) + 1],
        enabled: enabled,
        hint: switch (key) {
          'captain-vehicle-make' => 'مثل تويوتا',
          'captain-vehicle-model' => 'مثل يارس',
          'captain-vehicle-plate' => 'كما في الاستمارة',
          _ => null,
        },
      ),
    };
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => switch (screen.number) {
    23 when shell.auth.session != null => [
      ...shown,
      const ScreenAction('captain-23-city', 'المدينة', Rect.fromLTWH(20, 307, 350, 75), 23),
    ],
    24 => [
      ...shown,
      const ScreenAction('captain-24-identity', 'صورة الهوية', Rect.fromLTWH(20, 216, 350, 75), 24),
      const ScreenAction('captain-24-license', 'رخصة القيادة', Rect.fromLTWH(20, 307, 350, 75), 24),
    ],
    _ => shown,
  };

  @override
  void enter(BuildContext context, int screen) {
    if (shell.auth.session != null && (screen == 53 || _screens.contains(screen))) unawaited(_open(context, screen));
  }

  Future<void> _open(BuildContext c, int screen) async {
    final x = joining;
    await Future<void>.delayed(Duration.zero);
    if (!shell.here(c) || !await x.load()) {
      if (shell.here(c) && x.error != null && screen != 53) shell.notice(c, x.error!);
      return;
    }
    if (!shell.here(c)) return;
    final next = switch (x.step) {
      JoiningStep.profile => 23,
      JoiningStep.identity => 24,
      JoiningStep.vehicle => 25,
      _ => null,
    };
    if (screen == 53) {
      if (next != null) shell.go(c, next);
      return;
    }
    if (screen == 23 && shell.text('captain-join-name').isEmpty)
      shell.field('captain-join-name').text = x.captain!.fullName;
    final v = x.captain?.vehicle;
    if (screen == 25 && v != null) {
      for (final (i, value) in [v.make, v.model, v.plate, '${v.manufactureYear}'].indexed) {
        shell.field(_vehicleFields[i]).text = value;
      }
    }
  }

  @override
  Set<int>? get pressScreens => const {15, 23, 24, 25};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final t = action.target;
    if (screen == 15 && t == 25) return false;
    return _screens.contains(screen) && t != null ? _continue(c, screen, action) : null;
  }

  Future<bool> _continue(BuildContext c, int screen, ScreenAction action) async {
    final x = joining;
    if (await shell.occupied(c, x, () => x.busy)) return true;
    if (x.captain == null) {
      shell.notice(c, x.error ?? 'تعذر تحميل بياناتك');
      unawaited(_open(c, screen));
      return true;
    }
    if (action.id == 'captain-23-city') {
      await _chooseCity(c);
      return true;
    }
    if (action.id == 'captain-24-identity' || action.id == 'captain-24-license') {
      final license = action.id.endsWith('license');
      final image = await picker.image(c);
      if (image == null || !c.mounted || !shell.here(c)) return true;
      final expiry = await picker.expiry(c, license ? 'تاريخ انتهاء الرخصة' : 'تاريخ انتهاء الهوية');
      if (expiry != null && shell.here(c)) x.attach(image, expiry, license: license);
      return true;
    }
    if (screen == 23) {
      final name = shell.text('captain-join-name');
      // The document carries more than a first name.
      if (!isPersonName(name) || !name.contains(' ')) {
        shell.notice(c, x.city == null ? 'اكتب اسمك الكامل واختر المدينة' : 'اكتب اسمك الكامل كما في الهوية');
        return true;
      }
      if (x.city == null) {
        shell.notice(c, 'اختر المدينة');
        return true;
      }
      if (await x.register(shell.text('captain-join-name'))) {
        if (shell.here(c)) shell.go(c, 24, replace: true);
      } else if (shell.here(c)) {
        shell.notice(c, x.error ?? 'تعذر حفظ التسجيل');
      }
      return true;
    }
    if (screen == 24) {
      final number = shell.text('captain-join-number');
      final missing = switch ((number.length >= 8, x.identity != null, x.license != null)) {
        (false, false, false) => 'اكتب الرقم الوطني وأرفق صورتي الهوية والرخصة',
        (false, _, _) => 'اكتب الرقم الوطني كاملًا كما في الهوية',
        (_, false, false) => 'أرفق صورتي الهوية والرخصة',
        (_, false, _) => 'أرفق صورة الهوية',
        (_, _, false) => 'أرفق صورة الرخصة',
        _ => null,
      };
      if (missing != null) {
        shell.notice(c, missing);
        return true;
      }
      if (await x.submitIdentity(number)) {
        if (shell.disposed) return true;
        shell.field('captain-join-number').clear();
        if (shell.here(c)) {
          shell.notice(c, 'أُرسلت الهوية والرخصة للمراجعة');
          shell.go(c, 25, replace: true);
        }
      } else if (shell.here(c)) {
        shell.notice(c, x.error ?? 'تعذر إرسال الهوية');
      }
      return true;
    }
    await _saveVehicle(c);
    return true;
  }

  Future<void> _chooseCity(BuildContext c) async {
    final x = joining;
    final city = await showModalBottomSheet<City>(
      context: c,
      builder: (sheet) => SafeArea(
        child: ListView(
          shrinkWrap: true,
          children: [
            for (final city in x.cities)
              ListTile(
                key: ValueKey('city-${city.id}'),
                title: Text(city.name),
                onTap: () => Navigator.pop(sheet, city),
              ),
          ],
        ),
      ),
    );
    if (city != null && !shell.disposed) x.chooseCity(city);
  }

  Future<void> _saveVehicle(BuildContext c) async {
    final x = joining, values = [for (final f in _vehicleFields) shell.text(f)], year = int.tryParse(values[3]);
    if (values.every((v) => v.isEmpty)) return shell.notice(c, 'اكتب بيانات المركبة أولًا');
    for (final (i, name) in const ['ماركة المركبة', 'موديل المركبة', 'رقم اللوحة'].indexed) {
      if (values[i].isEmpty) return shell.notice(c, 'اكتب $name');
    }
    final newest = appClock.now().year + 1;
    if (year == null || year < 1980 || year > newest) {
      return shell.notice(c, 'اكتب سنة الصنع بين 1980 و$newest');
    }
    if (x.categories.isEmpty) {
      shell.notice(c, 'لا توجد فئات مركبات متاحة الآن');
      return;
    }
    final previous = x.captain?.vehicle;
    final extra = await showModalBottomSheet<(VehicleCategory, String)>(
      context: c,
      isScrollControlled: true,
      builder: (_) => VehicleDetailsSheet(x.categories, previous),
    );
    if (extra == null || !shell.here(c)) return;
    final (category, color) = extra;
    final done = await x.saveVehicle(
      VehicleInput(
        categoryId: category.id,
        make: values[0],
        model: values[1],
        plate: values[2],
        color: color,
        seats: category.seats,
        manufactureYear: year,
      ),
    );
    if (!shell.here(c)) return;
    if (!done) {
      shell.notice(c, x.error ?? 'تعذر حفظ المركبة');
      return;
    }
    shell.notice(c, 'حُفظت المركبة. ارفع وثائقها لتكتمل المراجعة');
    shell.go(c, 16, replace: true);
  }
}
