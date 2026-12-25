import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/error_message.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../data/preferences_repository.dart';

/// Language and notifications on the original rider 10 and captain 20.
final class PreferenceScreens extends ScreenFeature {
  PreferenceScreens(this.shell, this.repository);

  final ScreenShell shell;
  final PreferencesRepository repository;
  Preferences? _preferences;

  int get _screen => shell.role == 'rider' ? 10 : 20;

  @override
  Widget? value(String key, Text original) {
    final saved = _preferences;
    return switch (key) {
      'language' => slotText(
        original,
        saved == null
            ? '—'
            : saved.language == 'ar'
            ? 'العربية'
            : 'English',
      ),
      'push' => slotText(
        original,
        saved == null
            ? '—'
            : saved.pushEnabled
            ? 'مفعلة'
            : 'متوقفة',
      ),
      _ => null,
    };
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) {
    if (screen.number != _screen) return shown;
    final rider = shell.role == 'rider';
    return [
      ...shown,
      ScreenAction('design-language', 'اللغة', Rect.fromLTWH(20, rider ? 373 : 115, 350, 65), null),
      ScreenAction(
        'design-push',
        rider ? 'إشعارات الرحلات' : 'الإشعارات',
        Rect.fromLTWH(20, rider ? 449 : 191, 350, 65),
        null,
      ),
      if (rider) ...const [
        ScreenAction('design-app-settings', 'إعدادات التطبيق', Rect.fromLTWH(20, 297, 350, 65), null),
        ScreenAction('design-about', 'حول نُقلة', Rect.fromLTWH(20, 601, 350, 65), null),
      ],
    ];
  }

  @override
  void enter(BuildContext context, int screen) {
    if (shell.auth.session != null && screen == _screen) unawaited(_load(context));
  }

  @override
  Set<int>? get pressScreens => {_screen};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if (action.id == 'design-app-settings') {
      shell.notice(c, 'إعدادات التطبيق هي اللغة والإشعارات في السطرين التاليين');
      return true;
    }
    if (action.id == 'design-about') {
      await confirmChange(
        c,
        'حول نُقلة',
        const [
          'نُقلة تطبيق لطلب الرحلات في اليمن. ترى السعر قبل الحجز، وتدفع نقدًا أو إلكترونيًا بعد الرحلة.',
          'تتابع وصول الكابتن على الخريطة، ولا تبدأ الرحلة إلا برمز تعطيه له.',
          'للمساعدة افتح «الدعم» من القائمة.',
        ],
        const [],
        cancel: 'إغلاق',
      );
      return true;
    }
    if (action.id != 'design-language' && action.id != 'design-push') return null;
    await _change(c, language: action.id == 'design-language');
    return true;
  }

  Future<void> _load(BuildContext c) async {
    final epoch = shell.epoch;
    try {
      final p = await repository.read();
      if ((c.mounted && shell.live(c, epoch))) {
        _preferences = p;
        shell.redraw();
      }
    } catch (e) {
      if ((c.mounted && shell.live(c, epoch))) shell.notice(c, errorMessage(e));
    }
  }

  Future<void> _change(BuildContext c, {required bool language}) async {
    if (_preferences == null && !shell.locked) await _load(c);
    final now = _preferences;
    if (now == null || shell.locked || !c.mounted) return;
    final epoch = shell.epoch;
    shell.locked = true;
    shell.redraw();
    try {
      final stored = await (language ? repository.switchLanguage(now) : repository.switchPush(now));
      if (c.mounted && shell.live(c, epoch)) {
        _preferences = stored;
        shell.notice(
          c,
          language
              ? 'تصلك الرسائل والإشعارات ${stored.language == 'ar' ? 'بالعربية' : 'بالإنجليزية'}. شاشات التطبيق بالعربية'
              : stored.pushEnabled
              ? 'الإشعارات مفعلة الآن'
              : 'أُوقفت الإشعارات. تجدها في قائمة الإشعارات متى فتحت التطبيق',
        );
      }
    } catch (e) {
      if (c.mounted && shell.live(c, epoch)) shell.notice(c, errorMessage(e));
    } finally {
      shell.locked = false;
      shell.redraw();
    }
  }
}
