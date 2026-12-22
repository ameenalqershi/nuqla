import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../application/zone_desk.dart';
import '../zone_demand.dart';
import 'live_figures.dart';

/// Where riders are waiting now, on the original captain 10.
final class DemandScreens extends ScreenFeature {
  DemandScreens(this.shell, this.desk, {this.openLink});

  final ScreenShell shell;
  final ZoneDesk desk;
  final Future<bool> Function(Uri link)? openLink;
  late final _figures = LiveFigures(shell, error: () => desk.error);
  String get _waiting => desk.loading('demand') ? 'جارٍ التحميل' : 'غير متاح';

  @override
  void enter(BuildContext c, int screen) {
    if (screen == 10) _figures.watch(c, desk.loadDemand);
  }

  @override
  Widget? value(String key, Text original) => key.startsWith('demand-')
      ? fittedLine(
          original,
          _text(key),
          direction: TextDirection.rtl,
          alignment: original.textAlign == TextAlign.center ? null : Alignment.centerRight,
        )
      : null;

  String _text(String key) {
    if (key == 'demand-map') return 'خريطة غير حية';
    final demand = desk.demand == null ? null : rankedZones(desk.demand!.zones);
    switch (key) {
      case 'demand-top':
        if (demand == null) return _waiting;
        return demand.isEmpty
            ? 'لا توجد مناطق مفعلة في مدينتك'
            : '${demand.first.zoneName} • ${demandLevels[demand.first.demand]} الآن';
      case 'demand-zones':
        if (demand == null) return _waiting;
        final active = demand.where((z) => z.pendingTrips > 0).take(4);
        return active.isEmpty ? 'لا توجد طلبات بانتظار كابتن الآن' : active.map((z) => z.zoneName).join(' • ');
    }
    return '—';
  }

  @override
  Set<int>? get pressScreens => const {10, 53};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if (screen == 53) return action.target == 10 ? false : null;
    if (action.target != 1) return null;
    await _drive(c);
    return true;
  }

  Future<void> _drive(BuildContext c) async {
    final zones = desk.demand?.zones;
    if (zones == null) {
      if (!await desk.loadDemand() && c.mounted && shell.here(c))
        shell.notice(c, desk.error ?? 'خريطة الطلب غير متاحة');
      return;
    }
    final target = zones.isEmpty ? null : rankedZones(zones).first, center = target?.center;
    if (center == null) {
      shell.notice(c, 'لا توجد منطقة تتوجه إليها الآن');
      return;
    }
    final link = Uri.https('www.google.com', '/maps/dir/', {
      'api': '1',
      'destination': '${center.latitude},${center.longitude}',
      'travelmode': 'driving',
    });
    final opened = await openLink?.call(link) ?? false;
    if (!opened && c.mounted && shell.here(c)) shell.notice(c, 'تعذر فتح تطبيق الخرائط');
  }

  @override
  void dispose() => _figures.dispose();
}
