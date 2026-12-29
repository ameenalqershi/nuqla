import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../promotion_desk.dart';
import '../promotion_text.dart';

/// The captain's weekly goal, its reward and their level, on the original 13.
final class CaptainGoalScreens extends ScreenFeature {
  CaptainGoalScreens(this.shell, this.desk);

  final ScreenShell shell;
  final PromotionDesk desk;
  String get _waiting => desk.busy ? 'جارٍ التحميل' : 'غير متاح';

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == 13 ? desk.loadGoal() : null;

  @override
  void enter(BuildContext c, int screen) {
    if (screen == 13) _load(c);
  }

  Future<void> _load(BuildContext c) async {
    if (!await desk.loadGoal() && c.mounted && shell.here(c) && desk.error != null) shell.notice(c, desk.error!);
  }

  @override
  Widget? value(String key, Text original) => key.startsWith('promo-')
      ? fittedLine(
          original,
          _text(key),
          alignment: original.textAlign == TextAlign.center ? null : Alignment.centerRight,
        )
      : null;

  String _text(String key) {
    final goal = desk.goal;
    return switch (key) {
      'promo-goal-title' => goal == null ? 'هدف الأسبوع' : 'هدف الأسبوع • حتى ${promotionLastDay(goal.expiresAt)}',
      'promo-goal' =>
        goal != null
            ? '⁦${goal.progress} / ${goal.target}⁩ رحلة'
            : desk.loaded
            ? 'لا يوجد هدف هذا الأسبوع'
            : _waiting,
      'promo-reward-title' => 'مكافأة الهدف',
      'promo-reward' =>
        goal == null
            ? desk.loaded
                  ? 'لا توجد مكافأة حاليًا'
                  : _waiting
            : goal.progress >= goal.target
            ? 'تحققت • ${promotionMoney(goal.reward)} تُخصم من عمولتك'
            : promotionMoney(goal.reward),
      'promo-tier' => _tier(desk.performance),
      _ => '—',
    };
  }

  String _tier(CaptainPerformance? p) {
    final name = const {'bronze': 'برونزي', 'silver': 'فضي', 'gold': 'ذهبي', 'platinum': 'بلاتيني'}[p?.tier];
    if (name == null) return desk.loaded ? 'غير متاح الآن' : _waiting;
    return p!.nextTierTrips == null ? '$name • أعلى مستوى' : '$name • ⁦${p.tierTrips} / ${p.nextTierTrips}⁩ رحلة';
  }

  @override
  Set<int>? get pressScreens => const {11, 19};

  @override
  bool? activate(BuildContext c, int screen, ScreenAction action) => action.target == 13 ? false : null;
}
