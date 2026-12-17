import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shell/screen_feature.dart';
import 'trip_safety.dart';

/// Safety during a captain's trip, on the original 3, 4, 6, 15 and 18.
final class CaptainSafetyScreens extends ScreenFeature {
  CaptainSafetyScreens(this.safety);

  final TripSafety safety;

  /// What the call button of a trip offers now.
  String get callText => safety.contact.running == null ? 'لا توجد رحلة جارية' : 'اتصال بالراكب';

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) {
    ScreenAction at(String id, String label, double y, [double h = 65]) =>
        ScreenAction('safety-$id', label, Rect.fromLTWH(20, y, 350, h), screen.number);
    return [
      ...shown,
      ...switch (screen.number) {
        3 || 4 || 6 when safety.contact.running != null => [at('call-rider', 'اتصال بالراكب', 671, 48)],
        18 => [
          at('accident', 'إبلاغ عن حادث', 115),
          at('share', 'مشاركة حالة الرحلة', 191),
          at('emergency', 'رقم الطوارئ', 267),
        ],
        _ => const [],
      },
    ];
  }

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if (action.id == 'safety-call-rider') {
      await safety.contact.call(c, 'rider');
      return true;
    }
    if (screen == 15 && action.target == 18) return false;
    if (screen != 18 || action.target == null) return null;
    switch (action.id) {
      case 'safety-accident':
        await safety.accident(c);
      case 'safety-share':
        await safety.share(c);
      case 'safety-emergency':
        await safety.emergency(c);
    }
    return true;
  }
}
