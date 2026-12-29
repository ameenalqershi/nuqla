import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/app_clock.dart';
import '../../shared/person_details.dart';
import '../../shared/phone_number.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../support/presentation/support_call.dart';
import 'sign_in_extras.dart';
import 'staff_activation_dialog.dart';

/// Signing in on the original rider 1, 11, 12 and 49, captain 44 and control 38.
///
/// While nobody is signed in this feature answers every press, so no other
/// feature ever runs without a session.
final class SignInScreens extends ScreenFeature {
  SignInScreens(this.shell, this.api, {this.registersCaptains = false, this.dial});

  final ScreenShell shell;
  final NuqlaClient api;
  final bool registersCaptains;
  final Future<bool> Function(String)? dial;

  /// Whoever was working when the server ended the session reads why the app is back at its door.
  @override
  void enter(BuildContext context, int screen) {
    if (!shell.auth.endedByServer) return;
    shell.auth.endedByServer = false;
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (context.mounted) shell.notice(context, 'انتهت جلستك. سجّل الدخول من جديد، أو تواصل مع الدعم');
    });
  }

  static final _supportNumber = RegExp(r'\+[0-9]{7,15}');

  /// Staff gave their email and password, and the authenticator is asked for as well.
  bool _asksCode = false;
  String? _requestedPhone;

  @override
  Widget? value(String key, Text original) => switch (key) {
    'phone' => shell.input(
      key,
      original,
      keyboard: TextInputType.phone,
      hint: '+967 7XX XXX XXX',
      length: 16,
      autofill: const [AutofillHints.telephoneNumber],
      onChanged: _phoneEdited,
      onDone: () => _enter(key, (c) => shell.auth.challenge == null ? _send(c) : _verify(c)),
    ),
    // A code lives for minutes and serves once, so it is shown while it is typed.
    'otp' => shell.input(
      key,
      original,
      keyboard: TextInputType.number,
      length: 6,
      digits: true,
      hint: '••••••',
      // Rider 12 asks for nothing else.
      autofocus: shell.role == 'rider',
      autofill: const [AutofillHints.oneTimeCode],
      onDone: () => _enter(key, _verify),
    ),
    'admin-email' => shell.input(
      key,
      original,
      keyboard: TextInputType.emailAddress,
      hint: 'admin@nuqla.example',
      next: 'admin-secret',
      autofill: const [AutofillHints.username],
    ),
    'admin-secret' => Padding(
      // The button that shows the password stands at the end of the line.
      padding: const EdgeInsets.only(left: 34),
      child: shell.input(
        key,
        original,
        secret: true,
        keyboard: TextInputType.visiblePassword,
        length: 256,
        hint: '••••••••',
        autofill: const [AutofillHints.password],
        onDone: () => _enter(key, _admin),
      ),
    ),
    _ => null,
  };

  @override
  List<Widget> extras(BuildContext context, int screen) {
    if (shell.auth.session != null) return const [];
    final challenge = shell.auth.challenge;
    return switch ((shell.role, screen)) {
      ('control', 38) => [
        Positioned(
          left: 24,
          top: 230,
          width: 48,
          height: 48,
          child: RevealButton(
            key: const ValueKey('admin-secret-reveal'),
            shown: shell.fields.revealed('admin-secret'),
            onChanged: (shown) {
              shell.fields.reveal('admin-secret', shown: shown);
              shell.redraw();
            },
          ),
        ),
        if (_asksCode)
          Positioned(
            left: 20,
            top: 307,
            width: 350,
            child: ExtraField(
              label: 'رمز تطبيق المصادقة',
              note: 'افتح تطبيق المصادقة على هاتفك واكتب الرمز الظاهر لحسابك. يتغير الرمز كل 30 ثانية.',
              field: (original) => shell.input(
                'admin-code',
                original,
                keyboard: TextInputType.number,
                length: 6,
                digits: true,
                hint: '••••••',
                autofill: const [AutofillHints.oneTimeCode],
                onDone: () => _enter('admin-code', _admin),
              ),
            ),
          ),
      ],
      ('rider', 12) || ('captain', 44) when challenge != null && _requestedPhone != null => [
        Positioned(
          left: 20,
          top: shell.role == 'rider' ? 212 : 304,
          width: 350,
          child: CodeSent(
            key: ValueKey(challenge.challengeId),
            note: 'أرسلنا الرمز إلى ${phoneText(_requestedPhone!)}',
            resendAfter: challenge.resendAfter,
            onResend: () => _pressed(context, _resend),
          ),
        ),
      ],
      _ => const [],
    };
  }

  /// While a captain waits for the code, the offer to register makes room for sending it again.
  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) =>
      shell.role == 'captain' && screen.number == 44 && shell.auth.session == null && shell.auth.challenge != null
      ? [
          for (final action in shown)
            if (action.target != 23) action,
        ]
      : shown;

  /// Enter in the last field does what the button of the screen does.
  void _enter(String key, Future<void> Function(BuildContext) act) {
    if (shell.fields.node(key).context case final c?) _pressed(c, act);
  }

  void _pressed(BuildContext c, Future<void> Function(BuildContext) act) {
    if (!shell.here(c)) return;
    ScaffoldMessenger.maybeOf(c)?.hideCurrentSnackBar();
    unawaited(act(c));
  }

  /// Says what is missing and puts the cursor there.
  void _ask(BuildContext c, String key, String text) {
    shell.notice(c, text);
    shell.fields.focus(key);
  }

  /// A code belongs to the number it was sent to.
  void _phoneEdited(String typed) {
    if (shell.auth.challenge != null && yemenPhone(typed) != _requestedPhone) _forgetCode();
  }

  void _forgetCode() {
    shell.fields.forget('otp');
    shell.auth.changePhone();
  }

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
        await (shell.auth.challenge == null ? _send(c) : _verify(c));
        return true;
      case 'control' when screen == 38 && t == 1:
        await _admin(c);
        return true;
    }
    if (t == null) {
      if (_asksCode) {
        _asksCode = false;
        shell.fields.forget('admin-code');
        shell.redraw();
        return true;
      }
      if (shell.role != 'captain' || shell.auth.challenge == null) return false;
      _forgetCode();
      shell.fields.focus('phone');
      return true;
    }
    shell.notice(c, 'هذه العملية غير متاحة بعد');
    return true;
  }

  Future<bool?> _rider(BuildContext c, int screen, int? t) async {
    if (screen == 1 && t == 11) return false;
    if (screen == 11 && t == 12) {
      await _send(c);
      return true;
    }
    if (screen == 12 && t == 2) {
      await _verify(c);
      return true;
    }
    if (screen == 12 && t == null) {
      _forgetCode();
      return false;
    }
    if (screen == 49 && t == 12) {
      shell.backTo(c, 12);
      return true;
    }
    // The original "send the code again".
    if (screen == 49 && t == 11) {
      if (await _resend(c) && c.mounted) shell.backTo(c, 12);
      return true;
    }
    return null;
  }

  /// The email and the password first, then the code of the authenticator below them. What was
  /// typed stays until the server accepts it, so a mistake is corrected, not typed again.
  Future<void> _admin(BuildContext c) async {
    final email = shell.text('admin-email'), password = shell.field('admin-secret').text;
    if (!isEmailAddress(email)) {
      return _ask(c, 'admin-email', email.isEmpty ? 'أدخل بريدك الإلكتروني' : 'البريد الإلكتروني غير صحيح');
    }
    if (password.isEmpty) return _ask(c, 'admin-secret', 'أدخل كلمة المرور');
    final activation = password.trim().toUpperCase();
    if (staffActivationCode.hasMatch(activation)) {
      final activated = await showDialog<bool>(
        context: c,
        barrierDismissible: false,
        builder: (_) => StaffActivationDialog(api, email, activation),
      );
      if (activated != true || shell.disposed) return;
      // The code is used up; the new password goes in its place.
      shell.fields.forget('admin-secret');
      if (c.mounted) _ask(c, 'admin-secret', 'أدخل كلمة المرور الجديدة لتسجيل الدخول');
      return;
    }
    if (!_asksCode) {
      _asksCode = true;
      shell.redraw();
      shell.fields.focus('admin-code');
      return;
    }
    final code = shell.text('admin-code');
    if (code.length != 6) return _ask(c, 'admin-code', 'أدخل رمز المصادقة المكوّن من 6 أرقام');
    await shell.auth.adminLogin(email, password, code);
    if (shell.disposed) return;
    if (shell.auth.session != null) {
      _asksCode = false;
      shell.fields
        ..forget('admin-secret')
        ..forget('admin-code');
    } else if (c.mounted) {
      if (!shell.auth.codeRejected) return _ask(c, 'admin-code', shell.auth.error ?? 'تعذّر تسجيل الدخول');
      // The server does not say which of the three is wrong, so that nobody can find out by trying.
      shell.fields.forget('admin-code');
      _ask(c, 'admin-code', 'البريد أو كلمة المرور أو الرمز غير صحيح. صحّحها واكتب الرمز الجديد.');
    }
  }

  /// Sends the first code to the number that was typed.
  Future<void> _send(BuildContext c) async {
    final phone = yemenPhone(shell.text('phone'));
    if (phone == null) return _ask(c, 'phone', 'أدخل رقم هاتف يمني صحيح');
    if (!await _request(c, phone) || !c.mounted) return;
    if (shell.role == 'rider') {
      shell.go(c, 12);
    } else {
      shell.fields.focus('otp');
    }
  }

  /// Sends another code to the same number. False when none was sent.
  Future<bool> _resend(BuildContext c) async {
    final phone = _requestedPhone, current = shell.auth.challenge;
    if (phone == null || current == null) {
      shell.backTo(c, 11);
      return false;
    }
    final left = current.resendAfter.difference(appClock.now()).inSeconds + 1;
    if (left > 0 && current.resendAfter.isAfter(appClock.now())) {
      shell.notice(c, 'يمكنك طلب رمز جديد بعد $left ثانية');
      return false;
    }
    if (!await _request(c, phone)) return false;
    if (c.mounted) shell.notice(c, 'أرسلنا رمزًا جديدًا');
    shell.fields.focus('otp');
    return true;
  }

  Future<bool> _request(BuildContext c, String phone) async {
    await shell.auth.request(phone);
    if (!c.mounted) return false;
    if (shell.auth.error != null || shell.auth.challenge == null) {
      shell.notice(c, shell.auth.error ?? 'تعذر إرسال الرمز');
      return false;
    }
    _requestedPhone = phone;
    shell.fields.forget('otp');
    return true;
  }

  Future<void> _verify(BuildContext c) async {
    final code = shell.text('otp');
    if (shell.auth.challenge == null || code.length != 6) {
      return _ask(c, 'otp', 'أدخل رمز التحقق المكوّن من 6 أرقام');
    }
    await shell.auth.verify(code);
    if (!c.mounted || shell.auth.session != null) return;
    if (shell.auth.codeRejected) shell.fields.forget('otp');
    // Screen 49 is about the code. A stopped account or a lost connection is told as it is.
    if (shell.role == 'rider' && shell.auth.codeRejected) return shell.go(c, 49);
    // A stopped account cannot open the support screens: the number the server gives stays until it is closed.
    if (_supportNumber.firstMatch(shell.auth.error ?? '')?[0] case final phone?) {
      return offerSupportCall(
        c,
        shell,
        title: 'حسابك موقوف',
        reason: 'لمعرفة السبب أو إعادة تفعيل حسابك، تواصل مع الدعم على هذا الرقم:',
        contact: phone,
        phone: phone,
        dial: dial,
      );
    }
    _ask(c, 'otp', shell.auth.error ?? 'رمز غير صحيح');
  }

  /// Back from screen 49 the rider types the code again.
  @override
  void resume(BuildContext context, int screen) {
    if (shell.role == 'rider' && screen == 12 && shell.auth.session == null) shell.fields.focus('otp');
  }
}
