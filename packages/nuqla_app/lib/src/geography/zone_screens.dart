import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../pricing/application/pricing_edit_controller.dart' show pricingDay;
import '../shared/change_confirmation.dart';
import '../shared/proposal_controller.dart';
import '../staff/staff_sheets.dart' show chooseFrom;
import 'application/zone_desk.dart';

/// What the zone screens need from the running app.
final class ZoneHost {
  const ZoneHost({required this.role, required this.notice, required this.go, required this.here, required this.field, required this.input,
      this.openLink, this.openPrices, this.refresh = const Duration(seconds: 30)});
  final String role;
  final void Function(BuildContext, String) notice;
  final void Function(BuildContext, int) go;
  final bool Function(BuildContext) here;
  final TextEditingController Function(String) field;
  final Widget Function(String key, Text original, {int? length, TextInputType? keyboard, String? hint, bool enabled}) input;
  final Future<bool> Function(Uri link)? openLink;
  /// Opens the prices of one zone; null without a pricing screen.
  final void Function(BuildContext, String zoneId)? openPrices;
  final Duration refresh;
}

const _levels = {'high': 'طلب مرتفع', 'balanced': 'طلب متوسط', 'low': 'طلب منخفض'};

/// Busiest first; the names decide between equals so that rows do not jump.
List<ZoneDemand> _ranked(List<ZoneDemand> zones) {
  final order = _levels.keys.toList();
  return [...zones]..sort((a, b) {
    for (final difference in [order.indexOf(a.demand) - order.indexOf(b.demand), b.pendingTrips - a.pendingTrips]) {
      if (difference != 0) return difference;
    }
    return a.zoneName.compareTo(b.zoneName);
  });
}

/// Service zones on the original control 12 and 37, the live fleet on control 2, and
/// the demand by zone on captain 10.
final class ZoneScreens {
  ZoneScreens(this.desk, this.edit, this.host);
  final ZoneDesk desk;
  final ZoneEditController edit;
  final ZoneHost host;
  static const _rows = {'control-12-fig-19:2264': 0, 'control-12-fig-19:2266': 1, 'control-12-fig-19:2268': 2};
  int _offset = 0;
  bool _enabled = true, _saved = false;
  String _city = '';
  List<GeoPoint> _polygon = const [];
  Timer? _timer;

  List<ZoneEntry> get _entries => desk.entries ?? const [];
  ZoneEntry? _row(int index) => _offset + index < _entries.length ? _entries[_offset + index] : null;
  String _waiting(String what) => desk.loading(what) ? 'جارٍ التحميل' : 'غير متاح';

  void enter(BuildContext c, int screen) {
    switch ((host.role, screen)) {
      case ('control', 2): _watch(c, desk.loadFleet);
      case ('captain', 10): _watch(c, desk.loadDemand);
      case ('control', 12): _offset = 0; _load(c);
    }
  }

  Future<void> _load(BuildContext c) async {
    if (desk.may('getFleetSnapshot')) unawaited(desk.loadFleet());
    if (!await desk.loadZones() && c.mounted && host.here(c)) host.notice(c, desk.error ?? 'ليست لديك صلاحية عرض المناطق');
  }

  /// Live figures are read again while their screen is in front.
  void _watch(BuildContext c, Future<bool> Function() load) {
    _timer?.cancel();
    () async {
      if (!await load() && c.mounted && host.here(c) && desk.error != null) host.notice(c, desk.error!);
    }();
    _timer = Timer.periodic(host.refresh, (timer) {
      if (!c.mounted) { timer.cancel(); return; }
      if (host.here(c)) unawaited(load());
    });
  }

  void dispose() => _timer?.cancel();

  Widget value(String key, Text original) {
    if (key == 'zone-name' && edit.mode == ProposalMode.edit) {
      return host.input(key, original, length: 200, hint: 'اسم المنطقة', enabled: !edit.busy);
    }
    return FittedBox(fit: BoxFit.scaleDown, alignment: original.textAlign == TextAlign.center ? Alignment.center : Alignment.centerRight,
        child: Text(text(key), style: original.style, textDirection: TextDirection.rtl, textAlign: original.textAlign,
            textHeightBehavior: original.textHeightBehavior, maxLines: 1));
  }

  String text(String key) {
    if (key.startsWith('zone-row-')) return _rowText(int.parse(key.split('-').last), key.startsWith('zone-row-name'));
    final fleet = desk.fleet, demand = desk.demand == null ? null : _ranked(desk.demand!.zones);
    switch (key) {
      case 'fleet-counts': return fleet == null ? _waiting('fleet') : '${fleet.available} متاح • ${fleet.busy} في رحلة • ${fleet.offline} غير متصل';
      case 'fleet-zones':
        if (fleet == null) return _waiting('fleet');
        return fleet.zones.isEmpty ? 'لا توجد مناطق مفعلة' : _ranked(fleet.zones).take(3).map((z) => '${z.zoneName}: ${_levels[z.demand]}').join(' • ');
      case 'demand-top':
        if (demand == null) return _waiting('demand');
        return demand.isEmpty ? 'لا توجد مناطق مفعلة في مدينتك' : '${demand.first.zoneName} • ${_levels[demand.first.demand]} الآن';
      case 'demand-zones':
        if (demand == null) return _waiting('demand');
        final active = demand.where((z) => z.pendingTrips > 0).take(4);
        return active.isEmpty ? 'لا توجد طلبات بانتظار كابتن الآن' : active.map((z) => z.zoneName).join(' • ');
    }
    final shown = edit.shown;
    if (key == 'zone-save') {
      if (edit.busy) return 'جارٍ الإرسال';
      return switch (edit.mode) {
        ProposalMode.edit => 'حفظ المنطقة', ProposalMode.waiting => 'بانتظار مدير آخر', ProposalMode.review => 'مراجعة الاقتراح', _ => 'غير متاح للتعديل',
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
    final level = zone.enabled ? _levels[desk.demandOf(zone.id)?.demand] : null;
    return [zone.enabled ? 'مفعلة' : 'متوقفة', if (waits) 'تعديل بانتظار الاعتماد' else ?level].join(' • ');
  }

  List<ScreenAction> actions(int screen, List<ScreenAction> original) => switch ((host.role, screen)) {
    ('control', 12) => [
      for (final a in original)
        if (_rows[a.id] case final index?) ...[
          if (_row(index) != null) ScreenAction(a.id, _rowText(index, true), a.rect, a.target, visible: a.visible),
        ] else a,
    ],
    ('control', 37) => [...original,
      const ScreenAction('zone-city', 'المدينة', Rect.fromLTWH(20, 216, 350, 75), 37),
      const ScreenAction('zone-status', 'حالة الخدمة', Rect.fromLTWH(20, 307, 350, 75), 37),
      const ScreenAction('zone-multiplier', 'معامل السعر', Rect.fromLTWH(20, 398, 350, 75), 37)],
    _ => original,
  };

  /// Three zones at a time.
  bool swipe(int screen, double velocity) {
    if (host.role != 'control' || screen != 12) return false;
    if (velocity.abs() < 100) return true;
    final to = _offset + (velocity < 0 ? 3 : -3);
    if (to >= 0 && to < _entries.length) { _offset = to; desk.notify(); }
    return true;
  }

  /// Null when the press belongs to another feature, false to open the original target.
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final t = action.target;
    switch ((host.role, screen, t)) {
      case ('control', 1, 2):
        if (desk.may('getFleetSnapshot')) return false;
        host.notice(c, 'ليست لديك صلاحية عرض الأسطول المباشر'); return true;
      case ('control', 26, 25): return false;
      case ('control', 25, 12):
        if (desk.may('listZones')) return false;
        host.notice(c, 'ليست لديك صلاحية عرض المناطق'); return true;
      case ('control', 12, 37): return _open(c, action);
      case ('control', 37, _) when t != null: await _edit(c, action); return true;
      case ('control', 49, _) when _saved: _saved = false; Navigator.of(c).pop(); return true;
      case ('captain', 53, 10): return false;
      case ('captain', 10, 1): await _drive(c); return true;
      default: return null;
    }
  }

  Future<void> _drive(BuildContext c) async {
    final zones = desk.demand?.zones;
    if (zones == null) {
      if (!await desk.loadDemand() && c.mounted && host.here(c)) host.notice(c, desk.error ?? 'خريطة الطلب غير متاحة');
      return;
    }
    final target = zones.isEmpty ? null : _ranked(zones).first, center = target?.center;
    if (center == null) { host.notice(c, 'لا توجد منطقة تتوجه إليها الآن'); return; }
    final link = Uri.https('www.google.com', '/maps/dir/', {'api': '1', 'destination': '${center.latitude},${center.longitude}', 'travelmode': 'driving'});
    final opened = await host.openLink?.call(link) ?? false;
    if (!opened && c.mounted && host.here(c)) host.notice(c, 'تعذر فتح تطبيق الخرائط');
  }

  bool _open(BuildContext c, ScreenAction action) {
    final index = _rows[action.id];
    if (index == null) {
      if (!desk.canAdd) { host.notice(c, 'ليست لديك صلاحية إضافة المناطق'); return true; }
      if (desk.entries == null) { host.notice(c, 'انتظر تحميل المناطق أو ارجع وأعد فتحها'); return true; }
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
    host.field('zone-name').text = shown?.name ?? '';
    _enabled = shown?.enabled ?? true;
    _polygon = shown?.polygon ?? const [];
    _city = shown?.cityId ?? '';
    final open = desk.cities.where((x) => x.enabled);
    if (_city.isEmpty && open.length == 1) _city = open.first.id;
  }

  List<String> _lines(ZoneInput? before, ZoneInput after) => [
    if (before == null) ...['الاسم: ${after.name}', 'المدينة: ${desk.cityName(after.cityId) ?? 'غير معروفة'}', after.enabled ? 'تُفعَّل فور الاعتماد' : 'تبقى متوقفة بعد الاعتماد',
      'الحدود: ${_size(after.polygon)}', 'تبدأ بنسخة من أسعار المدينة الحالية']
    else ...[
      if (before.name != after.name) 'الاسم: من ${before.name} إلى ${after.name}',
      if (before.cityId != after.cityId) 'المدينة: من ${desk.cityName(before.cityId) ?? 'غير معروفة'} إلى ${desk.cityName(after.cityId) ?? 'غير معروفة'}',
      if (before.enabled != after.enabled) after.enabled ? 'تفعيل المنطقة' : 'إيقاف المنطقة عن الحجوزات الجديدة',
      if (!_same(before.polygon, after.polygon)) 'الحدود: من ${_size(before.polygon)} إلى ${_size(after.polygon)}',
    ],
  ];
  static String _size(List<GeoPoint> p) => '${p.length} ${p.length > 10 ? 'نقطة' : 'نقاط'} (${squareKilometers(p).toStringAsFixed(1)} كم²)';
  static bool _same(List<GeoPoint> a, List<GeoPoint> b) => a.length == b.length &&
      Iterable<int>.generate(a.length).every((i) => a[i].latitude == b[i].latitude && a[i].longitude == b[i].longitude);

  /// Control 37: propose a zone or a change, or decide on a colleague's proposal.
  Future<void> _edit(BuildContext c, ScreenAction action) async {
    final item = edit.item;
    if (edit.busy) return;
    if (item == null) { host.notice(c, 'ارجع إلى مناطق الخدمة وحدّثها'); return; }
    bool still() => c.mounted && host.here(c) && identical(edit.item, item);
    final stored = item.zone == null ? null : zoneInput(item.zone!), editing = edit.mode == ProposalMode.edit;
    switch (action.id) {
      case 'zone-multiplier':
        final zone = item.zone;
        if (zone == null || host.openPrices == null) { host.notice(c, 'تبدأ المنطقة بأسعار مدينتها، وتعدّلها بعد الاعتماد'); return; }
        final answer = await confirmChange(c, 'أسعار ${zone.name}', const ['لكل منطقة أسعارها الخاصة، ويبقى المعامل 1.0'], const [('prices', 'فتح أسعار المنطقة')]);
        if (answer != null && still() && c.mounted) host.openPrices!(c, zone.id);
        return;
      case 'zone-city':
        if (!editing) return;
        final open = desk.cities.where((x) => x.enabled).toList();
        if (open.length < 2) { if (open.isEmpty) host.notice(c, 'لا توجد مدن مفعلة'); return; }
        final city = await chooseFrom(c, 'المدينة', [for (final x in open) (x.id, x.name)]);
        if (city != null && still()) { _city = city; desk.notify(); }
        return;
      case 'zone-status':
        if (!editing) return;
        final enabled = await chooseFrom(c, 'حالة الخدمة', const [(true, 'مفعلة'), (false, 'متوقفة')]);
        if (enabled != null && still()) { _enabled = enabled; desk.notify(); }
        return;
    }
    switch (edit.mode) {
      case ProposalMode.unavailable: host.notice(c, 'ليست لديك صلاحية تعديل المناطق');
      case ProposalMode.waiting: host.notice(c, 'أرسلتَ هذا الاقتراح، ويعتمده مدير آخر قبل ${pricingDay(item.proposal!.expiresAt)}');
      case ProposalMode.review:
        final proposal = item.proposal!;
        final answer = await confirmChange(c, stored == null ? 'اعتماد منطقة جديدة' : 'اعتماد تعديل ${stored.name}', [
          if (proposal.requesterName case final name?) 'اقترحه: $name', ..._lines(stored, proposal.input),
        ], const [('approve', 'اعتماد'), ('counter', 'اقتراح قيم أخرى')]);
        if (answer == null || !still() || !c.mounted) return;
        if (answer == 'counter') { edit.counter(); _fill(); desk.notify(); return; }
        final done = await edit.approve();
        if (!c.mounted || !host.here(c)) return;
        if (!done) { host.notice(c, edit.error ?? 'تعذر الاعتماد'); return; }
        _back(c);
        _saved = true;
        host.go(c, 49);
      case ProposalMode.edit: await _propose(c, stored, still);
    }
  }

  Future<void> _propose(BuildContext c, ZoneInput? stored, bool Function() still) async {
    final name = host.field('zone-name').text.trim();
    if (name.isEmpty || _city.isEmpty) { host.notice(c, 'أدخل اسم المنطقة ومدينتها'); return; }
    while (true) {
      if (_polygon.isEmpty && !await _boundary(c, still)) return;
      if (!c.mounted) return;
      final input = ZoneInput(name: name, polygon: _polygon, enabled: _enabled, cityId: _city, priceMultiplierBasisPoints: 10000);
      final lines = _lines(stored, input);
      final answer = await confirmChange(c, stored == null ? 'مراجعة المنطقة الجديدة' : 'مراجعة تعديل ${stored.name}',
        lines.isEmpty ? ['لم تتغير أي قيمة', 'الحدود الحالية: ${_size(_polygon)}'] : [...lines, 'يسري فور اعتماد مدير آخر'],
        [('boundary', 'تغيير الحدود'), if (lines.isNotEmpty) ('send', 'إرسال للاعتماد')]);
      if (answer == null || !still() || !c.mounted) return;
      if (answer == 'boundary') {
        if (!await _boundary(c, still) || !c.mounted) return;
        continue;
      }
      final done = await edit.propose(input);
      if (!c.mounted || !host.here(c)) return;
      host.notice(c, done ? 'أُرسل الاقتراح، ولن يسري قبل أن يعتمده مدير آخر' : edit.error ?? 'تعذر إرسال الاقتراح');
      if (done) _back(c);
      return;
    }
  }

  Future<bool> _boundary(BuildContext c, bool Function() still) async {
    final typed = await askForText(c, 'حدود المنطقة', 'نقطة في كل سطر: خط العرض، خط الطول\nأو الصق مضلع GeoJSON', action: 'متابعة', length: 30000);
    if (typed == null || !still() || !c.mounted) return false;
    final points = readBoundary(typed);
    if (points == null) { host.notice(c, 'الحدود غير صالحة. اكتب ثلاث نقاط على الأقل، كل نقطة في سطر'); return false; }
    _polygon = points;
    return true;
  }

  void _back(BuildContext c) {
    Navigator.of(c).popUntil((r) => r.isFirst || r.settings.name == '/screen/12');
    unawaited(desk.loadZones());
  }
}
