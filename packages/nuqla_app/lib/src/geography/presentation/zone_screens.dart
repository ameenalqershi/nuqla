import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../pricing/application/pricing_edit_controller.dart' show pricingDay;
import '../../proposals/proposal_controller.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/choice_sheet.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../application/zone_desk.dart';
import '../zone_changes.dart';
import '../zone_demand.dart';

/// Service zones and their proposals, on the original control 12, 37 and 49.
final class ZoneScreens extends ScreenFeature {
  ZoneScreens(this.shell, this.desk, this.edit, {this.openPrices});

  final ScreenShell shell;
  final ZoneDesk desk;
  final ZoneEditController edit;

  /// Opens the prices of one zone; null without a pricing screen.
  final void Function(BuildContext, String zoneId)? openPrices;

  static const _rows = {'control-12-fig-19:2264': 0, 'control-12-fig-19:2266': 1, 'control-12-fig-19:2268': 2};
  int _offset = 0;
  bool _enabled = true, _saved = false;
  String _city = '';
  List<GeoPoint> _polygon = const [];

  List<ZoneEntry> get _entries => desk.entries ?? const [];
  ZoneEntry? _row(int index) => _offset + index < _entries.length ? _entries[_offset + index] : null;
  String _waiting(String what) => desk.loading(what) ? 'جارٍ التحميل' : 'غير متاح';

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == 12 ? desk.loadZones() : null;

  @override
  void enter(BuildContext c, int screen) {
    if (screen != 12) return;
    _offset = 0;
    _load(c);
  }

  Future<void> _load(BuildContext c) async {
    if (desk.may('getFleetSnapshot')) unawaited(desk.loadFleet());
    if (!await desk.loadZones() && c.mounted && shell.here(c))
      shell.notice(c, desk.error ?? 'ليست لديك صلاحية عرض المناطق');
  }

  @override
  Widget? value(String key, Text original) {
    if (!key.startsWith('zone-')) return null;
    if (key == 'zone-name' && edit.mode == ProposalMode.edit) {
      return shell.input(key, original, length: 200, hint: 'اسم المنطقة', enabled: !edit.busy);
    }
    return fittedLine(
      original,
      _text(key),
      direction: TextDirection.rtl,
      alignment: original.textAlign == TextAlign.center ? null : Alignment.centerRight,
    );
  }

  String _text(String key) {
    if (key.startsWith('zone-row-')) return _rowText(int.parse(key.split('-').last), key.startsWith('zone-row-name'));
    final shown = edit.shown;
    if (key == 'zone-save') {
      if (edit.busy) return 'جارٍ الإرسال';
      return switch (edit.mode) {
        ProposalMode.edit => 'حفظ المنطقة',
        ProposalMode.waiting => 'بانتظار مدير آخر',
        ProposalMode.review => 'مراجعة الاقتراح',
        _ => 'غير متاح للتعديل',
      };
    }
    if (shown == null) return 'غير متاح';
    final editing = edit.mode == ProposalMode.edit;
    return switch (key) {
      'zone-name' => shown.name,
      'zone-city' => desk.cityName(editing ? _city : shown.cityId) ?? 'اختر المدينة',
      'zone-status' => (editing ? _enabled : shown.enabled) ? 'مفعلة' : 'متوقفة',
      'zone-multiplier' => '1.0',
      _ => '—',
    };
  }

  String _rowText(int index, bool title) {
    final entry = _row(index);
    if (entry == null) {
      if (index != 0) return '';
      if (desk.entries == null) return title ? _waiting('zones') : '';
      return title ? 'لا توجد مناطق بعد' : 'أضف أول منطقة من الأسفل';
    }
    final zone = entry.zone, waits = entry.proposal != null;
    if (title) return zone?.name ?? entry.proposal!.input.name;
    if (zone == null) return 'منطقة جديدة بانتظار الاعتماد';
    final level = zone.enabled ? demandLevels[desk.demandOf(zone.id)?.demand] : null;
    return [zone.enabled ? 'مفعلة' : 'متوقفة', if (waits) 'تعديل بانتظار الاعتماد' else ?level].join(' • ');
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> original) => switch (screen.number) {
    12 => [
      for (final a in original)
        if (_rows[a.id] case final index?) ...[
          if (_row(index) != null) ScreenAction(a.id, _rowText(index, true), a.rect, a.target, visible: a.visible),
        ] else
          a,
    ],
    37 => [
      ...original,
      const ScreenAction('zone-city', 'المدينة', Rect.fromLTWH(20, 216, 350, 75), 37),
      const ScreenAction('zone-status', 'حالة الخدمة', Rect.fromLTWH(20, 307, 350, 75), 37),
      const ScreenAction('zone-multiplier', 'معامل السعر', Rect.fromLTWH(20, 398, 350, 75), 37),
    ],
    _ => original,
  };

  /// Three zones at a time.
  @override
  bool hasBelow(int screen) => screen == 12 && _offset + 3 < _entries.length;

  @override
  bool swipe(BuildContext c, int screen, double velocity) {
    if (screen != 12) return false;
    if (velocity.abs() < 100) return true;
    final to = _offset + (velocity < 0 ? 3 : -3);
    if (to >= 0 && to < _entries.length) {
      _offset = to;
      desk.notify();
    }
    return true;
  }

  /// Null when the press belongs to another feature, false to open the original target.
  @override
  Set<int>? get pressScreens => const {12, 25, 26, 37, 49};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final t = action.target;
    switch ((screen, t)) {
      case (26, 25):
        return false;
      case (25, 12):
        if (desk.may('listZones')) return false;
        shell.notice(c, 'ليست لديك صلاحية عرض المناطق');
        return true;
      case (12, 37):
        return _open(c, action);
      case (37, _) when t != null:
        await _edit(c, action);
        return true;
      case (49, _) when _saved:
        _saved = false;
        Navigator.of(c).pop();
        return true;
      default:
        return null;
    }
  }

  bool _open(BuildContext c, ScreenAction action) {
    final index = _rows[action.id];
    if (index == null) {
      if (!desk.canAdd) {
        shell.notice(c, 'ليست لديك صلاحية إضافة المناطق');
        return true;
      }
      if (desk.entries == null) {
        shell.notice(c, 'انتظر تحميل المناطق أو ارجع وأعد فتحها');
        return true;
      }
      edit.begin(const ZoneEntry());
    } else {
      final entry = _row(index);
      if (entry == null) return true;
      edit.begin(entry);
    }
    _fill();
    return false;
  }

  void _fill() {
    final shown = edit.shown;
    shell.field('zone-name').text = shown?.name ?? '';
    _enabled = shown?.enabled ?? true;
    _polygon = shown?.polygon ?? const [];
    _city = shown?.cityId ?? '';
    final open = desk.cities.where((x) => x.enabled);
    if (_city.isEmpty && open.length == 1) _city = open.first.id;
  }

  /// Control 37: propose a zone or a change, or decide on a colleague's proposal.
  Future<void> _edit(BuildContext c, ScreenAction action) async {
    final item = edit.item;
    if (edit.busy) return;
    if (item == null) {
      shell.notice(c, 'ارجع إلى مناطق الخدمة وحدّثها');
      return;
    }
    bool still() => c.mounted && shell.here(c) && identical(edit.item, item);
    final stored = item.zone == null ? null : zoneInput(item.zone!), editing = edit.mode == ProposalMode.edit;
    switch (action.id) {
      case 'zone-multiplier':
        final zone = item.zone;
        if (zone == null || openPrices == null) {
          shell.notice(c, 'تبدأ المنطقة بأسعار مدينتها، وتعدّلها بعد الاعتماد');
          return;
        }
        final answer = await confirmChange(
          c,
          'أسعار ${zone.name}',
          const ['لكل منطقة أسعارها الخاصة، ويبقى المعامل 1.0'],
          const [('prices', 'فتح أسعار المنطقة')],
        );
        if (answer != null && still() && c.mounted) openPrices!(c, zone.id);
        return;
      case 'zone-city':
        if (!editing) return;
        final open = desk.cities.where((x) => x.enabled).toList();
        if (open.length < 2) {
          if (open.isEmpty) shell.notice(c, 'لا توجد مدن مفعلة');
          return;
        }
        final city = await chooseFrom(c, 'المدينة', [for (final x in open) (x.id, x.name)]);
        if (city != null && still()) {
          _city = city;
          desk.notify();
        }
        return;
      case 'zone-status':
        if (!editing) return;
        final enabled = await chooseFrom(c, 'حالة الخدمة', const [(true, 'مفعلة'), (false, 'متوقفة')]);
        if (enabled != null && still()) {
          _enabled = enabled;
          desk.notify();
        }
        return;
    }
    switch (edit.mode) {
      case ProposalMode.unavailable:
        shell.notice(c, 'ليست لديك صلاحية تعديل المناطق');
      case ProposalMode.waiting:
        shell.notice(c, 'أرسلتَ هذا الاقتراح، ويعتمده مدير آخر قبل ${pricingDay(item.proposal!.expiresAt)}');
      case ProposalMode.review:
        final proposal = item.proposal!;
        final answer = await confirmChange(
          c,
          stored == null ? 'اعتماد منطقة جديدة' : 'اعتماد تعديل ${stored.name}',
          [
            if (proposal.requesterName case final name?) 'اقترحه: $name',
            ...zoneChanges(stored, proposal.input, cityName: desk.cityName),
          ],
          const [('approve', 'اعتماد'), ('counter', 'اقتراح قيم أخرى')],
        );
        if (answer == null || !still() || !c.mounted) return;
        if (answer == 'counter') {
          edit.counter();
          _fill();
          desk.notify();
          return;
        }
        final done = await edit.approve();
        if (!c.mounted || !shell.here(c)) return;
        if (!done) {
          shell.notice(c, edit.error ?? 'تعذر الاعتماد');
          return;
        }
        _back(c);
        _saved = true;
        shell.go(c, 49);
      case ProposalMode.edit:
        await _propose(c, stored, still);
    }
  }

  Future<void> _propose(BuildContext c, ZoneInput? stored, bool Function() still) async {
    final name = shell.field('zone-name').text.trim();
    if (name.isEmpty || _city.isEmpty) {
      shell.notice(c, 'أدخل اسم المنطقة ومدينتها');
      return;
    }
    if (name.characters.length < 2) {
      shell.notice(c, 'اسم المنطقة قصير. اكتب حرفين على الأقل');
      shell.fields.focus('zone-name');
      return;
    }
    final zones = (desk.entries ?? const <ZoneEntry>[]).map((e) => e.zone).whereType<Zone>();
    if (stored?.name.trim() != name && zones.any((z) => z.cityId == _city && z.name.trim() == name)) {
      shell.notice(c, 'توجد منطقة بهذا الاسم في المدينة. اختر اسمًا آخر');
      shell.fields.focus('zone-name');
      return;
    }
    while (true) {
      if (_polygon.isEmpty && !await _boundary(c, still)) return;
      if (!c.mounted) return;
      final input = ZoneInput(
        name: name,
        polygon: _polygon,
        enabled: _enabled,
        cityId: _city,
        priceMultiplierBasisPoints: 10000,
      );
      final lines = zoneChanges(stored, input, cityName: desk.cityName);
      final answer = await confirmChange(
        c,
        stored == null ? 'مراجعة المنطقة الجديدة' : 'مراجعة تعديل ${stored.name}',
        lines.isEmpty
            ? ['لم تتغير أي قيمة', 'الحدود الحالية: ${boundarySize(_polygon)}']
            : [...lines, 'يسري فور اعتماد مدير آخر'],
        [('boundary', 'تغيير الحدود'), if (lines.isNotEmpty) ('send', 'إرسال للاعتماد')],
      );
      if (answer == null || !still() || !c.mounted) return;
      if (answer == 'boundary') {
        if (!await _boundary(c, still) || !c.mounted) return;
        continue;
      }
      final done = await edit.propose(input);
      if (!c.mounted || !shell.here(c)) return;
      shell.notice(c, done ? 'أُرسل الاقتراح، ولن يسري قبل أن يعتمده مدير آخر' : edit.error ?? 'تعذر إرسال الاقتراح');
      if (done) _back(c);
      return;
    }
  }

  Future<bool> _boundary(BuildContext c, bool Function() still) async {
    final typed = await askForText(
      c,
      'حدود المنطقة',
      'نقطة في كل سطر: خط العرض، خط الطول\nأو الصق مضلع GeoJSON',
      action: 'متابعة',
      length: 30000,
    );
    if (typed == null || !still() || !c.mounted) return false;
    final points = readBoundary(typed);
    if (points == null) {
      shell.notice(c, 'الحدود غير صالحة. اكتب ثلاث نقاط على الأقل، كل نقطة في سطر');
      return false;
    }
    _polygon = points;
    return true;
  }

  void _back(BuildContext c) {
    Navigator.of(c).popUntil((r) => r.isFirst || r.settings.name == '/screen/12');
    unawaited(desk.loadZones());
  }
}
