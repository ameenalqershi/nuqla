import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/choice_sheet.dart';
import '../../shared/person_details.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../staff_access_controller.dart';
import '../staff_sheets.dart';

/// Roles and new colleagues on the original control 23, 35 and 44.
final class StaffScreens extends ScreenFeature {
  StaffScreens(this.shell, this.staff);

  final ScreenShell shell;
  final StaffAccessController staff;

  static const _groups = [
    'عرض الرحلات',
    'إعادة تعيين الكابتن',
    'تعديل التسعير',
    'اعتماد التسويات',
    'عرض التقارير',
    'إدارة المستخدمين',
  ];
  static const _rows = {
    'control-23-fig-19:2346': 0,
    'control-23-fig-19:2348': 1,
    'control-23-fig-19:2350': 2,
    'control-23-fig-19:2352': 3,
  };

  @override
  Widget? value(String key, Text original) {
    if (!key.startsWith('control-staff-') && !key.startsWith('control-role-')) return null;
    final x = staff, index = int.tryParse(key.split('-').last) ?? -1;
    if (key.startsWith('control-staff-role-')) {
      final role = index < x.roles.length ? x.roles[index] : null, title = key.contains('-title-');
      if (role == null)
        return slotText(
          original,
          !title
              ? ''
              : index != 0
              ? ''
              : x.busy
              ? 'جارٍ التحميل'
              : 'الأدوار غير متاحة',
        );
      return slotText(original, title ? role.name : role.description ?? '');
    }
    if (key.startsWith('control-role-value-')) {
      return slotText(
        original,
        x.selected == null
            ? '—'
            : switch (x.allowed(index)) {
                true => 'مسموح',
                false => 'غير مسموح',
                null => 'مسموح جزئيًا',
              },
      );
    }
    return switch (key) {
      'control-role-name' => slotText(original, x.selected?.name ?? 'اختر دورًا'),
      'control-staff-name' => shell.input(key, original, length: 100, enabled: !x.busy, next: 'control-staff-email'),
      'control-staff-email' => shell.input(
        key,
        original,
        length: 254,
        enabled: !x.busy,
        keyboard: TextInputType.emailAddress,
      ),
      'control-staff-role' => slotText(original, x.draftRole?.name ?? 'اختر الدور'),
      'control-staff-city' => slotText(original, x.draftCity?.name ?? 'اختر المدينة'),
      _ => slotText(original, '—'),
    };
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => switch (screen.number) {
    35 => [
      ...shown,
      const ScreenAction('control-35-role', 'الدور', Rect.fromLTWH(20, 307, 350, 75), 35),
      const ScreenAction('control-35-city', 'المدينة', Rect.fromLTWH(20, 398, 350, 75), 35),
    ],
    44 => [
      ...shown,
      for (final (i, name) in _groups.indexed)
        ScreenAction('control-44-group-$i', name, Rect.fromLTWH(20, 120 + 76.0 * i, 350, 65), 44),
    ],
    _ => shown,
  };

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == 23 ? staff.load() : null;

  @override
  void enter(BuildContext context, int screen) {
    if (screen == 23 || screen == 35 && !staff.loaded) unawaited(_load(context));
  }

  Future<void> _load(BuildContext c) async {
    await staff.load();
    if (staff.error != null && shell.here(c)) shell.notice(c, staff.error!);
  }

  @override
  Set<int>? get pressScreens => const {23, 26, 35, 44};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final t = action.target;
    if (screen == 26 && t == 23) return false;
    if (t == null || !const [23, 35, 44].contains(screen)) return null;
    if (await shell.occupied(c, staff, () => staff.busy)) return true;
    return switch (screen) {
      23 => _openRole(c, action),
      44 => _editRole(c, action),
      _ => _create(c, action),
    };
  }

  Future<bool> _openRole(BuildContext c, ScreenAction action) async {
    final x = staff;
    if (action.target == 35) {
      if (x.canCreate) return false;
      shell.denied(c, 'إضافة الموظفين خارج صلاحياتك');
      return true;
    }
    final index = _rows[action.id] ?? -1;
    if (index < 0 || index >= x.roles.length) return true;
    final role = x.roles[index];
    x.select(role);
    final edit = await showModalBottomSheet<bool>(
      context: c,
      isScrollControlled: true,
      builder: (_) => StaffRoleSheet(x, role),
    );
    if (edit == true && shell.here(c)) shell.go(c, 44);
    return true;
  }

  Future<bool> _editRole(BuildContext c, ScreenAction action) async {
    final x = staff;
    if (action.id.startsWith('control-44-group-')) {
      if (!x.canEditRole) {
        shell.denied(c, 'تعديل الأدوار خارج صلاحياتك');
      } else {
        x.toggle(int.parse(action.id.split('-').last));
      }
      return true;
    }
    if (!x.changed) {
      shell.notice(c, 'لم تتغير أي صلاحية');
      return true;
    }
    if (await x.saveRole()) {
      if (shell.here(c)) shell.go(c, 49, replace: true);
    } else if (shell.here(c)) {
      shell.notice(c, x.error ?? 'تعذر حفظ الصلاحيات');
    }
    return true;
  }

  Future<bool> _create(BuildContext c, ScreenAction action) async {
    final x = staff;
    if (action.id == 'control-35-role') {
      final role = await chooseFrom(c, 'الدور', [
        for (final r in x.roles)
          if (!x.isOwner(r)) (r, r.name),
      ]);
      if (role != null) x.chooseRole(role);
      return true;
    }
    if (action.id == 'control-35-city') {
      final city = await chooseFrom(c, 'المدينة', [for (final v in x.cities) (v, v.name)]);
      if (city != null) x.chooseCity(city);
      return true;
    }
    final name = shell.text('control-staff-name'), email = shell.text('control-staff-email');
    final missing = !isPersonName(name)
        ? 'اكتب اسم الموظف بحرفين على الأقل'
        : !isEmailAddress(email)
        ? 'أدخل بريدًا صحيحًا مثل name@example.com'
        : x.draftRole == null
        ? 'اختر دور الموظف'
        : x.draftCity == null
        ? 'اختر مدينة الموظف'
        : null;
    if (missing != null) {
      shell.notice(c, missing);
      return true;
    }
    final created = await x.create(name, email);
    if (!shell.here(c)) return true;
    if (created == null) {
      shell.notice(c, x.error ?? 'تعذر إنشاء الحساب');
      return true;
    }
    shell.field('control-staff-name').clear();
    shell.field('control-staff-email').clear();
    if (created.activationCode != null) await showActivation(c, created);
    if (shell.here(c)) shell.go(c, 49, replace: true);
    return true;
  }
}
