import 'package:nuqla_app/src/shared/app_clock.dart';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/phone_number.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import 'staff_activation_dialog.dart';

/// Signing in on the original rider 1, 11, 12 and 49, captain 44 and control 38.
///
/// While nobody is signed in this feature answers every press, so no other
/// feature ever runs without a session.
final class SignInScreens extends ScreenFeature {
  SignInScreens(this.shell, this.api, {this.registersCaptains = false});

  final ScreenShell shell;
  final NuqlaClient api;
  final bool registersCaptains;
  bool _adminOtp = false;
  String? _adminPassword;
  String? _requestedPhone;

  @override
  Widget? value(String key, Text original) => switch (key) {
    'phone' => shell.input(
      key,
      original,
      keyboard: TextInputType.phone,
      hint: '+967 7XX XXX XXX',
      length: 16,
      enabled: shell.auth.challenge == null,
    ),
    'otp' => shell.input(
      key,
      original,
      keyboard: TextInputType.number,
      length: 6,
      digits: true,
      secret: true,
      hint: '••••••',
      // Rider 12 asks for nothing else.
      autofocus: shell.role == 'rider',
    ),
    'admin-email' => shell.input(
      key,
      original,
      keyboard: TextInputType.emailAddress,
      hint: 'admin@nuqla.example',
      enabled: !_adminOtp,
    ),
    'admin-secret-label' => slotText(original, _adminOtp ? 'رمز تطبيق المصادقة' : 'كلمة المرور'),
    'admin-secret' => shell.input(
      key,
      original,
      secret: true,
      keyboard: _adminOtp ? TextInputType.number : TextInputType.visiblePassword,
      length: _adminOtp ? 6 : 256,
      digits: _adminOtp,
      hint: '••••••',
    ),
    _ => null,
  };

  @override
  Set<int>? get pressScreens => shell.auth.session == null ? null : const {};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if (shell.auth.session != null) return null;
    final t = action.target;
    switch (shell.role) {
      case 'rider':
        if (await _rider(c, screen, t) case final handled?) return handled;
      case 'captain' when screen == 44 && t == 23 && registersCaptains:
        shell.notice(c, 'أدخل رقم هاتفك ثم رمز التحقق، وسنكمل تسجيلك بعدها');
        return true;
      case 'captain' when screen == 44 && t == 1:
        await (shell.auth.challenge == null ? _request(c) : _verify(c));
        return true;
      case 'control' when screen == 38 && t == 1:
        await _admin(c);
        return true;
    }
    if (t == null) {
      if (shell.role != 'control' || !_adminOtp) return false;
      _leaveOtp();
      return true;
    }
    shell.notice(c, 'هذه العملية غير متاحة بعد');
    return true;
  }

  Future<bool?> _rider(BuildContext c, int screen, int? t) async {
    if (screen == 1 && t == 11) return false;
    if (screen == 11 && t == 12) {
      await _request(c);
      return true;
    }
    if (screen == 12 && t == 2) {
      await _verify(c);
      return true;
    }
    if (screen == 12 && t == null) {
      shell.auth.changePhone();
      shell.field('otp').clear();
      return false;
    }
    if (screen == 49 && t == 12) {
      shell.go(c, 12, replace: true);
      return true;
    }
    if (screen == 49 && t == 11) {
      shell.auth.changePhone();
      shell.go(c, 11, replace: true);
      return true;
    }
    return null;
  }

  /// The password first, then the code of the authenticator.
  Future<void> _admin(BuildContext c) async {
    if (!_adminOtp) {
      if (!shell.text('admin-email').contains('@') || shell.field('admin-secret').text.isEmpty) {
        shell.notice(c, 'أدخل البريد وكلمة المرور');
        return;
      }
      final code = shell.text('admin-secret').toUpperCase();
      if (staffActivationCode.hasMatch(code)) {
        await showDialog<void>(
          context: c,
          barrierDismissible: false,
          builder: (_) => StaffActivationDialog(api, shell.text('admin-email'), code),
        );
        if (!shell.disposed) shell.field('admin-secret').clear();
        return;
      }
      _adminPassword = shell.field('admin-secret').text;
      shell.field('admin-secret').clear();
      _adminOtp = true;
      shell.redraw();
      return;
    }
    if (!RegExp(r'^[0-9]{6}$').hasMatch(shell.text('admin-secret'))) {
      shell.notice(c, 'أدخل رمز المصادقة');
      return;
    }
    await shell.auth.adminLogin(shell.text('admin-email'), _adminPassword!, shell.text('admin-secret'));
    if (c.mounted && shell.auth.session == null) {
      _leaveOtp();
      shell.notice(c, shell.auth.error ?? 'تعذّر تسجيل الدخول');
    }
  }

  void _leaveOtp() {
    _adminOtp = false;
    _adminPassword = null;
    shell.field('admin-secret').clear();
    shell.redraw();
  }

  Future<void> _request(BuildContext c, {bool resend = false}) async {
    final phone = resend ? _requestedPhone : yemenPhone(shell.text('phone'));
    if (phone == null) {
      shell.notice(c, 'أدخل رقم هاتف يمني صحيح');
      return;
    }
    final current = shell.auth.challenge;
    if (resend && current != null && current.resendAfter.isAfter(appClock.now().toUtc())) {
      shell.notice(c, 'لم ينته وقت انتظار إعادة الإرسال');
      return;
    }
    await shell.auth.request(phone);
    if (!c.mounted) return;
    if (shell.auth.error != null || shell.auth.challenge == null) {
      shell.notice(c, shell.auth.error ?? 'تعذر إرسال الرمز');
      return;
    }
    _requestedPhone = phone;
    shell.field('otp').clear();
    shell.notice(c, 'أدخل الرمز المرسل إلى ${phoneText(phone)}');
    if (shell.role == 'rider') shell.go(c, 12, replace: resend);
  }

  Future<void> _verify(BuildContext c) async {
    final code = shell.text('otp');
    if (shell.auth.challenge == null || !RegExp(r'^[0-9]{6}$').hasMatch(code)) {
      shell.notice(c, 'أدخل رمز التحقق المكوّن من 6 أرقام');
      return;
    }
    await shell.auth.verify(code);
    if (!c.mounted) return;
    if (shell.auth.session == null) {
      // Screen 49 is about the code. A stopped account or a lost connection is told as it is.
      if (shell.role == 'rider' && shell.auth.codeRejected)
        shell.go(c, 49);
      else
        shell.notice(c, shell.auth.error ?? 'رمز غير صحيح');
    }
  }
}
