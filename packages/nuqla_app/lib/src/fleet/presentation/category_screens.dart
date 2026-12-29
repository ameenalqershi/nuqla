import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../pricing/application/pricing_edit_controller.dart' show pricingDay;
import '../../proposals/proposal_controller.dart';
import '../../shared/arabic_count.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/choice_sheet.dart';
import '../../shared/numbers.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../application/category_edit_controller.dart';
import '../application/fleet_summary_controller.dart';
import '../application/scoped_categories.dart';

/// Vehicle categories on the original control 11, and changing one on 59.
final class CategoryScreens extends ScreenFeature {
  CategoryScreens(this.shell, this.categories, this.editor, this.fleet, {required this.showsExpired});

  final ScreenShell shell;
  final ScopedCategories categories;
  final CategoryEditController editor;
  final FleetSummaryController fleet;

  /// Whether the captains with expired documents may be opened from here.
  final bool Function() showsExpired;
  bool _enabled = true;

  static const _rows = {'control-11-fig-32:2832': 0, 'control-11-fig-32:2834': 1, 'control-11-fig-32:2836': 2};
  static const _inputs = ['category-name', 'category-seats', 'category-requirements'];

  @override
  Widget? value(String key, Text original) {
    if (!key.startsWith('category-')) return null;
    if (editor.mode != ProposalMode.edit || !_inputs.contains(key)) return slotText(original, _text(key));
    final seats = key == 'category-seats';
    return shell.input(
      key,
      original,
      enabled: !editor.busy,
      length: key == 'category-name'
          ? 120
          : seats
          ? 2
          : 2000,
      keyboard: seats ? TextInputType.number : null,
      next: switch (key) {
        'category-name' => 'category-seats',
        'category-seats' => 'category-requirements',
        _ => null,
      },
      hint: key == 'category-requirements' ? 'دون متطلبات إضافية' : null,
    );
  }

  String _text(String key) {
    final edit = editor;
    if (key == 'category-save') {
      if (edit.busy) return 'جارٍ الإرسال';
      return switch (edit.mode) {
        ProposalMode.edit => 'حفظ الفئة',
        ProposalMode.waiting => 'بانتظار اعتماد مدير آخر',
        ProposalMode.review => 'مراجعة الاقتراح',
        _ => 'التعديل غير متاح',
      };
    }
    if (key == 'category-expired-count' || key.startsWith('category-count-')) {
      final summary = fleet.vehicles;
      if (summary == null) return 'العدد غير متاح';
      if (key == 'category-expired-count') return countedText(summary.expiredDocumentVehicles, 'مركبة');
      final category = categories.at(int.parse(key.split('-').last));
      final row = category == null
          ? null
          : summary.categories.where((x) => x.categoryId.toLowerCase() == category.id.toLowerCase()).firstOrNull;
      return row == null ? 'العدد غير متاح' : countedText(row.vehicleCount, 'مركبة');
    }
    if (key.startsWith('category-name-')) {
      final i = int.parse(key.split('-').last);
      if (categories.loading) return 'جارٍ التحميل';
      return categories.at(i)?.name ?? 'غير متاح';
    }
    final item = edit.shown;
    if (item == null) return 'غير متاح';
    return switch (key) {
      'category-name' => item.name,
      'category-seats' => item.seats.toString(),
      'category-status' => (edit.mode == ProposalMode.edit ? _enabled : item.enabled) ? 'مفعلة' : 'متوقفة',
      'category-requirements' => item.vehicleRequirements ?? 'غير محددة',
      _ => '—',
    };
  }

  void _fill() {
    final shown = editor.shown;
    shell.field('category-name').text = shown?.name ?? '';
    shell.field('category-seats').text = shown == null ? '' : '${shown.seats}';
    shell.field('category-requirements').text = shown?.vehicleRequirements ?? '';
    _enabled = shown?.enabled ?? true;
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => switch (screen.number) {
    11 => [
      for (final a in shown)
        if (_rows[a.id] case final index?) ...[
          if (categories.at(index) case final category?)
            ScreenAction(a.id, category.name, a.rect, null, visible: a.visible),
        ] else if (a.target == null || a.target == 8 && showsExpired())
          a,
    ],
    59 => [...shown, const ScreenAction('control-59-status', 'حالة الخدمة', Rect.fromLTWH(20, 308, 350, 75), 59)],
    _ => shown,
  };

  @override
  Future<void>? refresh(BuildContext context, int screen) =>
      screen == 11 ? Future.wait([fleet.loadVehicles(), categories.load()]) : null;

  @override
  void enter(BuildContext context, int screen) {
    if (screen == 11) {
      unawaited(fleet.loadVehicles());
      unawaited(categories.load());
    } else if (screen != 59 && screen != 49) {
      categories.reset();
    }
  }

  @override
  void resume(BuildContext context, int screen) {
    if (screen == 11) enter(context, screen);
  }

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if (action.id == 'control-26-fig-19:2368' || action.id == 'control-06-fig-19:2238') return false;
    final t = action.target;
    if (screen == 11) {
      if (_rows[action.id] case final index?) {
        _open(c, index, action.label);
        return true;
      }
      if (t != null) return true;
      categories.reset();
      return false;
    }
    if (screen == 59 && t != null) {
      await _change(c, action);
      return true;
    }
    if (screen != 49 || editor.item == null) return null;
    // A saved change is reviewed on the refreshed list.
    Navigator.of(c).pop();
    return true;
  }

  void _open(BuildContext c, int index, String shown) {
    final category = categories.at(index);
    if (category == null || shown != category.name || !categories.select(category.id)) return;
    editor.begin(category);
    _fill();
    shell.go(c, 59);
  }

  /// Screen 59: propose a category change, or decide on a colleague's proposal.
  Future<void> _change(BuildContext c, ScreenAction action) async {
    final edit = editor, item = edit.item;
    if (edit.busy) return;
    if (item == null) return shell.notice(c, 'ارجع إلى إدارة المركبات وحدّثها');
    if (action.id == 'control-59-status') {
      if (edit.mode != ProposalMode.edit) return;
      final enabled = await chooseFrom(c, 'حالة الخدمة', const [(true, 'مفعلة'), (false, 'متوقفة')]);
      if (enabled == null || !identical(edit.item, item)) return;
      _enabled = enabled;
      return shell.redraw();
    }
    switch (edit.mode) {
      case ProposalMode.unavailable:
        shell.notice(c, 'ليست لديك صلاحية تعديل الفئات');
      case ProposalMode.waiting:
        shell.notice(c, 'أرسلتَ هذا التعديل، ويعتمده مدير آخر قبل ${pricingDay(item.pendingChange!.expiresAt)}');
      case ProposalMode.review:
        await _decide(c, item);
      case ProposalMode.edit:
        await _propose(c, item);
    }
  }

  Future<void> _decide(BuildContext c, VehicleCategory item) async {
    final edit = editor, change = item.pendingChange!, current = categoryInput(item);
    final answer = await confirmChange(
      c,
      'اعتماد تعديل ${item.name}',
      [
        if (change.requesterName case final name?) 'اقترحه: $name',
        ...categoryDifferences(current, change.input),
        if (change.vehiclesToReview > 0) 'يتوقف ${change.vehiclesToReview} من المركبات المعتمدة حتى تُراجع من جديد',
      ],
      const [('approve', 'اعتماد التعديل'), ('counter', 'اقتراح قيم أخرى')],
    );
    if (answer == null || !shell.here(c) || !identical(edit.item, item)) return;
    if (answer == 'counter') {
      edit.counter();
      _fill();
      shell.redraw();
      return;
    }
    final done = await edit.approve();
    if (!shell.here(c)) return;
    if (!done) {
      shell.notice(c, edit.error ?? 'تعذر اعتماد التعديل');
      return;
    }
    _back(c);
    shell.go(c, 49);
  }

  Future<void> _propose(BuildContext c, VehicleCategory item) async {
    final edit = editor, current = categoryInput(item);
    final name = shell.text('category-name'),
        seats = scaledNumber('${shell.field('category-seats').text}.0', 1),
        needs = shell.text('category-requirements');
    if (name.isEmpty || seats == null || seats < 10) {
      shell.notice(c, name.isEmpty ? 'أدخل اسم الفئة' : 'أدخل عدد الركاب رقمًا صحيحًا من 1 إلى 14');
      return;
    }
    if (name.characters.length < 2) return shell.notice(c, 'اسم الفئة قصير. اكتب حرفين على الأقل');
    if (seats > 140) return shell.notice(c, 'عدد الركاب من 1 إلى 14');
    final others = categories.all.where((o) => o.id != item.id);
    if (others.any((o) => o.name.trim() == name)) return shell.notice(c, 'توجد فئة بهذا الاسم. اختر اسمًا آخر');
    final input = VehicleCategoryInput(
      name: name,
      seats: seats ~/ 10,
      enabled: _enabled,
      vehicleRequirements: needs.isEmpty ? null : needs,
    );
    final lines = categoryDifferences(current, input);
    if (lines.isEmpty) {
      shell.notice(c, 'لم تتغير أي قيمة');
      return;
    }
    final answer = await confirmChange(
      c,
      'مراجعة تعديل ${item.name}',
      [
        ...lines,
        if (input.vehicleRequirements != current.vehicleRequirements)
          'تغيير المتطلبات يوقف كل مركبات الفئة حتى تُراجع من جديد'
        else if (input.seats > current.seats)
          'تتوقف المركبات التي تقل مقاعدها عن ${input.seats}',
        'يسري فور اعتماد مدير آخر',
      ],
      const [('send', 'إرسال للاعتماد')],
    );
    if (answer == null || !shell.here(c) || !identical(edit.item, item)) return;
    final done = await edit.propose(input);
    if (!shell.here(c)) return;
    shell.notice(c, done ? 'أُرسل التعديل، ولن يسري قبل أن يعتمده مدير آخر' : edit.error ?? 'تعذر إرسال التعديل');
    if (done) _back(c);
  }

  void _back(BuildContext c) {
    Navigator.of(c).popUntil((r) => r.isFirst || r.settings.name == '/screen/11');
    unawaited(categories.load());
    unawaited(fleet.loadVehicles());
  }
}
