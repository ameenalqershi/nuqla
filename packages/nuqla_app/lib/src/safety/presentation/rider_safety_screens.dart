import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/choice_sheet.dart';
import '../../shared/phone_number.dart';
import '../../shared/yemen_time.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../safety_desk.dart';
import 'trip_safety.dart';

/// Safety during a rider's trip, on the original 33 to 36, 41 and 57.
final class RiderSafetyScreens extends ScreenFeature {
  RiderSafetyScreens(this.shell, this.safety);

  final ScreenShell shell;
  final TripSafety safety;
  SafetyDesk get desk => safety.desk;

  /// What the contact row of a trip offers now.
  String get contactText => safety.contact.running == null ? 'الاتصال بالدعم' : 'اتصال بالكابتن   •   مشاركة الرحلة';

  @override
  Widget? value(String key, Text original) => key.startsWith('safety-') ? slotText(original, _text(key)) : null;

  String _text(String key) {
    final trip = safety.contact.trip(), link = desk.linkFor(trip), phone = safety.trustedPhone();
    return switch (key) {
      'safety-share-status' => switch (trip?.status) {
        'assigned' || 'arriving' => 'الكابتن في الطريق إليك',
        'arrived' => 'وصل الكابتن',
        'inProgress' => 'الرحلة جارية',
        _ => 'لا توجد رحلة جارية',
      },
      'safety-share-link' =>
        link == null
            ? 'ينتهي بانتهاء الرحلة • اضغط لإيقاف المشاركة'
            : 'فعّال حتى ${auditTime(link.expiresAt)} • اضغط للإيقاف',
      'safety-share-contact' => phone == null ? 'أضف رقم الطوارئ من معلوماتك' : phoneText(phone),
      _ => '—',
    };
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) {
    ScreenAction at(String id, String label, double y, [double h = 65]) =>
        ScreenAction('safety-$id', label, Rect.fromLTWH(20, y, 350, h), screen.number);
    final running = safety.contact.running != null;
    return [
      ...shown,
      ...switch (screen.number) {
        33 || 34 || 36 when running => [at('reach', 'اتصال بالكابتن أو مشاركة الرحلة', 615, 48)],
        57 => [at('share-stop', 'إيقاف المشاركة', 196), at('share-trusted', 'إرسال إلى جهة الاتصال', 272)],
        _ => const [],
      },
    ];
  }

  /// null: not a safety action. false: go to the original target.
  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final t = action.target;
    if (action.id == 'safety-reach') {
      final way = await chooseFrom(c, 'رحلتك الآن', const [
        ('call', 'الاتصال بالكابتن'),
        ('share', 'مشاركة الرحلة'),
        ('support', 'الاتصال بالدعم'),
      ]);
      if (way == null || !shell.here(c)) return true;
      if (way == 'call') {
        await safety.contact.call(c, 'captain');
        return true;
      }
      if (way == 'support') {
        await safety.callSupport(c);
        return true;
      }
    }
    if (t == 57 && const [34, 36].contains(screen) || action.id == 'safety-reach') {
      if (safety.contact.running == null) {
        shell.notice(c, 'لا توجد رحلة جارية لمشاركتها');
        return true;
      }
      shell.go(c, 57);
      return true;
    }
    if (screen == 36 && t == 41) return false;
    if (screen == 41 && action.id == 'rider-41-fig-32:2602') {
      await safety.emergency(c);
      return true;
    }
    if (screen == 57) {
      if (action.id == 'rider-57-local-1-None-20-754') {
        await safety.share(c);
        return true;
      }
      if (action.id == 'safety-share-stop') {
        await safety.stop(c);
        return true;
      }
      if (action.id == 'safety-share-trusted') {
        if (safety.trustedPhone() == null) {
          shell.go(c, 13);
        } else {
          await safety.share(c, trusted: true);
        }
        return true;
      }
    }
    return null;
  }
}
