import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../application/zone_desk.dart';
import '../zone_demand.dart';
import 'live_figures.dart';

/// Where the captains are now, on the original control 2.
final class LiveFleetScreens extends ScreenFeature {
  LiveFleetScreens(this.shell, this.desk);

  final ScreenShell shell;
  final ZoneDesk desk;
  late final _figures = LiveFigures(shell, error: () => desk.error);
  String get _waiting => desk.loading('fleet') ? 'جارٍ التحميل' : 'غير متاح';

  @override
  void enter(BuildContext c, int screen) {
    if (screen == 2) _figures.watch(c, desk.loadFleet);
  }

  @override
  Widget? value(String key, Text original) => key.startsWith('fleet-')
      ? fittedLine(
          original,
          _text(key),
          direction: TextDirection.rtl,
          alignment: original.textAlign == TextAlign.center ? null : Alignment.centerRight,
        )
      : null;

  String _text(String key) {
    final fleet = desk.fleet;
    switch (key) {
      case 'fleet-counts':
        return fleet == null ? _waiting : '${fleet.available} متاح • ${fleet.busy} في رحلة • ${fleet.offline} غير متصل';
      case 'fleet-zones':
        if (fleet == null) return _waiting;
        return fleet.zones.isEmpty
            ? 'لا توجد مناطق مفعلة'
            : rankedZones(fleet.zones).take(3).map((z) => '${z.zoneName}: ${demandLevels[z.demand]}').join(' • ');
    }
    return '—';
  }

  @override
  Set<int>? get pressScreens => const {1};

  @override
  bool? activate(BuildContext c, int screen, ScreenAction action) {
    if (action.target != 2) return null;
    if (desk.may('getFleetSnapshot')) return false;
    shell.notice(c, 'ليست لديك صلاحية عرض الأسطول المباشر');
    return true;
  }

  @override
  void dispose() => _figures.dispose();
}
