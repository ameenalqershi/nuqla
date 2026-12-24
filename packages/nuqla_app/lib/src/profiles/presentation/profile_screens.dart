import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/person_details.dart';
import '../../shared/phone_number.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../application/profile_controller.dart';

/// The person's own details on the original rider 8 and 13 and captain 45.
final class ProfileScreens extends ScreenFeature {
  ProfileScreens(this.shell, this.profile, {this.trustedPhoneScreens = const {}});

  final ScreenShell shell;
  final ProfileController profile;

  /// Screens that offer the emergency number, so they need the profile too.
  final Set<int> trustedPhoneScreens;

  /// False while the details are read again, so old values cannot be saved.
  bool loaded = false;

  (int, int) get _editor => shell.role == 'rider' ? (13, 8) : (45, 15);

  bool get _editable => loaded && profile.profile != null;

  @override
  Widget? value(String key, Text original) => switch (key) {
    'name' => shell.input(key, original, length: 100, hint: 'الاسم', enabled: _editable, next: 'email'),
    'email' => shell.input(
      key,
      original,
      keyboard: TextInputType.emailAddress,
      length: 254,
      enabled: _editable,
      next: 'emergency',
    ),
    'emergency' => shell.input(
      key,
      original,
      keyboard: TextInputType.phone,
      length: 16,
      hint: '+967',
      enabled: _editable,
    ),
    'profile-name' => slotText(original, profile.profile?.fullName ?? '—'),
    'profile-phone' => slotText(original, profile.profile?.phone ?? '—'),
    _ => null,
  };

  @override
  void enter(BuildContext context, int screen) {
    if (trustedPhoneScreens.contains(screen) && profile.profile == null) unawaited(_load(context));
    if (shell.auth.session == null) return;
    final edit = screen == _editor.$1;
    if (edit || shell.role == 'rider' && screen == 8) unawaited(_load(context, edit: edit));
  }

  @override
  Set<int>? get pressScreens => {_editor.$1};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if ((screen, action.target) != _editor) return null;
    await _save(c, _editor.$2);
    return true;
  }

  Future<void> _load(BuildContext c, {bool edit = false}) async {
    final epoch = shell.epoch;
    if (profile.busy) return;
    loaded = false;
    if (await profile.load() && (c.mounted && shell.live(c, epoch))) {
      loaded = true;
      if (edit) {
        final p = profile.profile!;
        shell.field('name').text = p.fullName;
        shell.field('email').text = p.email ?? '';
        shell.field('emergency').text = p.emergencyPhone ?? '';
      }
      shell.redraw();
    } else if ((c.mounted && shell.live(c, epoch)) && profile.error != null) {
      shell.notice(c, profile.error!);
    }
  }

  /// The server books only for a rider with a name, and a new rider has none yet.
  /// Asks for it once, where it is needed. False when the rider backs out.
  Future<bool> ensureName(BuildContext c) async {
    final epoch = shell.epoch;
    // Without an answer the server decides, as it does for every booking.
    if (profile.profile == null && !await profile.load()) return true;
    final known = profile.profile!;
    if (known.fullName.trim().isNotEmpty) return true;
    if (!c.mounted || !shell.live(c, epoch)) return false;
    final name = (await askForText(c, 'ما اسمك؟', 'الاسم الذي يراه الكابتن', action: 'متابعة', length: 100))?.trim();
    if (name == null || !c.mounted || !shell.live(c, epoch)) return false;
    if (!isPersonName(name)) {
      shell.notice(c, 'اكتب اسمك لإكمال الحجز');
      return false;
    }
    final saved = await profile.save(name, known.email, known.emergencyPhone);
    if (!saved && c.mounted && shell.live(c, epoch)) shell.notice(c, profile.error ?? 'تعذّر حفظ الاسم');
    return saved;
  }

  Future<void> _save(BuildContext c, int target) async {
    if (profile.busy) return;
    if (!loaded || profile.profile == null) {
      shell.notice(c, 'لم تكتمل قراءة بياناتك. أعد فتح الصفحة');
      return;
    }
    if (!isPersonName(shell.text('name'))) {
      shell.notice(c, 'اكتب اسمك بحرفين على الأقل');
      return;
    }
    final epoch = shell.epoch;
    final email = shell.text('email');
    final emergency = shell.text('emergency');
    if (email.isNotEmpty && !isEmailAddress(email)) {
      shell.notice(c, 'أدخل بريدًا صحيحًا مثل name@example.com');
      return;
    }
    final normalized = emergency.isEmpty ? null : yemenPhone(emergency);
    if (emergency.isNotEmpty && normalized == null) {
      shell.notice(c, 'أدخل رقم طوارئ صحيح');
      return;
    }
    if (normalized != null && normalized == profile.profile!.phone) {
      shell.notice(c, 'رقم الطوارئ لشخص آخر غيرك');
      return;
    }
    final known = profile.profile!;
    if (shell.text('name').trim() == known.fullName.trim() && (email.isEmpty ? null : email) == known.email &&
        normalized == known.emergencyPhone) {
      shell.notice(c, 'لم تتغير أي قيمة');
      return;
    }
    if (await profile.save(shell.text('name'), email.isEmpty ? null : email, normalized) && shell.live(c, epoch)) {
      shell.notice(c, 'تم حفظ البيانات');
      shell.go(c, target, replace: true);
    } else if (shell.live(c, epoch)) {
      shell.notice(c, profile.error ?? 'تعذّر الحفظ');
    }
  }
}
