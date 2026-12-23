import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/choice_sheet.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../notice_composer.dart';

/// The original control 60 and 61, and their result on control 49.
final class NoticeScreens extends ScreenFeature {
  NoticeScreens(this.shell, this.x);

  final ScreenShell shell;
  final NoticeComposer x;

  static String people(String audience, int n) {
    final (one, two, few, many) = switch (audience) {
      'captains' => ('كابتن واحد', 'كابتنان', 'كباتن', 'كابتنًا'),
      'riders' => ('عميل واحد', 'عميلان', 'عملاء', 'عميلًا'),
      'staff' => ('موظف واحد', 'موظفان', 'موظفين', 'موظفًا'),
      _ => ('شخص واحد', 'شخصان', 'أشخاص', 'شخصًا'),
    };
    return switch (n) {
      0 => 'لا أحد',
      1 => one,
      2 => two,
      _ => '$n ${n % 100 > 2 && n % 100 < 11 ? few : many}',
    };
  }

  @override
  void enter(BuildContext c, int screen) {
    if (screen != 60 || !x.canSend || x.cities != null) return;
    unawaited(
      x.loadCities().then((done) {
        if (!done && x.error != null && c.mounted && shell.here(c)) shell.notice(c, x.error!);
      }),
    );
  }

  /// Null when the press belongs to another feature, false to open the original target.
  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if (action.target == 60 && const [25, 26].contains(screen)) {
      if (!x.canSend) {
        shell.notice(c, 'ليست لديك صلاحية إرسال الإشعارات');
        return true;
      }
      shell.field('notice-title').clear();
      x.clear();
      return false;
    }
    if (screen == 49 && x.sent != null && action.target != null) {
      Navigator.of(
        c,
      ).popUntil((r) => r.isFirst || !const ['/screen/49', '/screen/61', '/screen/60'].contains(r.settings.name));
      shell.field('notice-title').clear();
      x.clear();
      return true;
    }
    if (action.target == null || screen != 60 && screen != 61) return null;
    switch (action.id) {
      case 'notice-audience':
        final value = await chooseFrom(c, 'الجمهور', [for (final e in noticeAudiences.entries) (e.key, e.value)]);
        if (value != null) x.write(audience: value);
        return true;
      case 'notice-city':
        final open = x.cities;
        if (open == null) {
          enter(c, screen);
          return true;
        }
        final value = await chooseFrom<int>(c, 'المدينة', [
          for (final (i, v) in open.indexed) (i, v.name),
          (-1, 'كل المدن'),
        ]);
        if (value != null) x.chooseCity(value < 0 ? null : open[value]);
        return true;
      case 'notice-body':
        final value = await askForText(c, 'نص الإشعار', x.body.isEmpty ? 'اكتب الرسالة' : x.body, action: 'حفظ');
        if (value != null && value.trim().isNotEmpty) x.write(body: value.trim());
        return true;
    }
    if (screen == 60 && !x.cityChosen) {
      shell.notice(c, 'اختر المدينة أولًا');
      return true;
    }
    if (await shell.occupied(c, x, () => x.busy)) return true;
    if (screen == 60) {
      final done = await x.review(shell.field('notice-title').text);
      if (!c.mounted || !shell.here(c)) return true;
      if (!done) {
        shell.notice(c, x.error ?? 'تعذر تجهيز الإشعار. حاول مرة أخرى');
        return true;
      }
      if (x.preview!.recipientCount == 0) {
        shell.notice(c, 'لا يوجد أحد في هذا الجمهور');
        return true;
      }
      shell.go(c, 61);
      return true;
    }
    final done = await x.send();
    if (!c.mounted || !shell.here(c)) return true;
    if (done) {
      shell.go(c, 49);
    } else {
      shell.notice(c, x.error ?? 'تعذر إرسال الإشعار');
    }
    return true;
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> original) => screen.number != 60
      ? original
      : [
          ...original,
          const ScreenAction('notice-audience', 'الجمهور', Rect.fromLTWH(20, 126, 350, 75), 60),
          const ScreenAction('notice-city', 'المدينة', Rect.fromLTWH(20, 217, 350, 75), 60),
          const ScreenAction('notice-body', 'النص', Rect.fromLTWH(20, 399, 350, 75), 60),
        ];

  @override
  Widget? value(String key, Text original) {
    if (!(key.startsWith('notice-') || key.startsWith('outcome-') && x.sent != null)) return null;
    if (key == 'notice-title') return shell.input(key, original, length: 200, hint: 'عنوان الإشعار');
    return Text(
      text(key, original.data ?? ''),
      style: original.style,
      textDirection: TextDirection.rtl,
      textAlign: original.textAlign,
      textHeightBehavior: original.textHeightBehavior,
      maxLines: key == 'outcome-note' ? 2 : 1,
      overflow: TextOverflow.ellipsis,
    );
  }

  String text(String key, String original) {
    final preview = x.preview;
    return switch (key) {
      'notice-audience' => noticeAudiences[x.audience]!,
      'notice-city' || 'notice-sent-city' => x.cityName,
      'notice-body' => x.body.isEmpty ? 'اكتب الرسالة' : x.body.replaceAll('\n', ' '),
      'notice-count' => preview == null ? 'راجع الإشعار من جديد' : people(preview.audience, preview.recipientCount),
      'notice-time' => 'الآن',
      'notice-sent-body' => x.reviewedBody.replaceAll('\n', ' '),
      'notice-confirm' => x.busy ? 'جارٍ الإرسال' : 'تأكيد الإرسال',
      'outcome-title' when x.sent != null => 'تم إرسال الإشعار',
      'outcome-note' when x.sent != null =>
        'يصل إلى ${people(x.audience, x.sent!)} خلال لحظات. سُجّل الإرسال في سجل التدقيق.',
      'outcome-action' when x.sent != null => 'العودة للإدارة',
      _ => original,
    };
  }
}
