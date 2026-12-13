import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import '../application/auth_controller.dart';

class LoginPage extends StatefulWidget {
  const LoginPage({super.key, required this.controller, required this.role});
  final AuthController controller;
  final String role;
  @override
  State<LoginPage> createState() => _LoginPageState();
}
class _LoginPageState extends State<LoginPage> {
  final _form = GlobalKey<FormState>();
  final _phone = TextEditingController();
  final _code = TextEditingController();
  final _email = TextEditingController();
  final _password = TextEditingController();
  Timer? _timer;
  @override
  void initState() { super.initState(); _timer = Timer.periodic(const Duration(seconds: 1), (_) { if (mounted && widget.controller.challenge != null) setState(() {}); }); }
  @override
  void dispose() { _timer?.cancel(); for (final c in [_phone, _code, _email, _password]) { c.dispose(); } super.dispose(); }
  void _submit() {
    if (!_form.currentState!.validate()) return;
    final c = widget.controller;
    if (widget.role == 'control') { c.adminLogin(_email.text.trim(), _password.text, _code.text); }
    else if (c.challenge != null) { c.verify(_code.text); }
    else { c.request('+967${_phone.text}'); }
  }
  @override
  Widget build(BuildContext context) {
    final c = widget.controller;
    final challenge = c.challenge;
    final wait = challenge == null ? 0 : challenge.resendAfter.difference(DateTime.now().toUtc()).inSeconds.clamp(0, 60);
    return Scaffold(body: SafeArea(child: Center(child: SingleChildScrollView(
      padding: const EdgeInsets.all(24), child: ConstrainedBox(constraints: const BoxConstraints(maxWidth: 440),
      child: Form(key: _form, child: AutofillGroup(child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        const Icon(Icons.local_taxi_rounded, size: 64, color: Color(0xFF006F79)),
        const SizedBox(height: 16),
        Text('نُقلة', textAlign: TextAlign.center, style: Theme.of(context).textTheme.displaySmall?.copyWith(fontWeight: FontWeight.bold)),
        const SizedBox(height: 8),
        Text(widget.role == 'control' ? 'تسجيل دخول الإدارة' : widget.role == 'captain' ? 'أهلًا بك كابتن' : 'مشوارك يبدأ من هنا', textAlign: TextAlign.center, style: Theme.of(context).textTheme.titleLarge),
        const SizedBox(height: 32),
        if (widget.role == 'control') ...[
          TextFormField(key: const ValueKey('login-email'), controller: _email, enabled: !c.busy, autofillHints: const [AutofillHints.username], keyboardType: TextInputType.emailAddress,
            decoration: const InputDecoration(labelText: 'البريد الإلكتروني'), validator: (v) => v != null && v.contains('@') ? null : 'أدخل بريدًا صحيحًا'),
          const SizedBox(height: 16),
          TextFormField(key: const ValueKey('login-password'), controller: _password, enabled: !c.busy, obscureText: true, autofillHints: const [AutofillHints.password],
            decoration: const InputDecoration(labelText: 'كلمة المرور'), validator: (v) => (v?.isNotEmpty ?? false) ? null : 'أدخل كلمة المرور'),
          const SizedBox(height: 16),
        ] else if (challenge == null) ...[
          TextFormField(key: const ValueKey('login-phone'), controller: _phone, enabled: !c.busy, keyboardType: TextInputType.phone, textDirection: TextDirection.ltr,
            inputFormatters: [FilteringTextInputFormatter.digitsOnly, LengthLimitingTextInputFormatter(9)],
            decoration: const InputDecoration(labelText: 'رقم الهاتف', prefixText: '+967 ', hintText: '7xxxxxxxx'),
            validator: (v) => RegExp(r'^7[0-9]{8}$').hasMatch(v ?? '') ? null : 'أدخل رقم الهاتف المكوّن من 9 أرقام'),
        ] else ...[
          Text('أدخل رمز التحقق المرسل إلى +967${_phone.text}', textAlign: TextAlign.center),
          TextButton(onPressed: c.busy ? null : () { _code.clear(); c.changePhone(); }, child: const Text('تغيير رقم الهاتف')),
        ],
        if (challenge != null || widget.role == 'control') TextFormField(
          key: const ValueKey('login-code'), controller: _code, enabled: !c.busy, keyboardType: TextInputType.number, textDirection: TextDirection.ltr,
          autofillHints: const [AutofillHints.oneTimeCode], inputFormatters: [FilteringTextInputFormatter.digitsOnly, LengthLimitingTextInputFormatter(6)],
          decoration: InputDecoration(labelText: widget.role == 'control' ? 'رمز تطبيق المصادقة' : 'رمز التحقق'), validator: (v) => v?.length == 6 ? null : 'أدخل الرمز المكوّن من 6 أرقام'),
        if (c.error != null) Padding(padding: const EdgeInsets.only(top: 16), child: Semantics(liveRegion: true, child: Text(c.error!, key: const ValueKey('auth-error'), style: TextStyle(color: Theme.of(context).colorScheme.error)))),
        const SizedBox(height: 24),
        FilledButton(key: const ValueKey('login-submit'), onPressed: c.busy ? null : _submit,
          child: c.busy ? const SizedBox(width: 24, height: 24, child: CircularProgressIndicator(strokeWidth: 2)) : Text(challenge != null || widget.role == 'control' ? 'تسجيل الدخول' : 'إرسال رمز التحقق')),
        if (challenge != null) TextButton(onPressed: c.busy || wait > 0 ? null : () { _code.clear(); c.request('+967${_phone.text}'); }, child: Text(wait > 0 ? 'إعادة الإرسال بعد $wait ثانية' : 'إعادة إرسال الرمز')),
      ]))),
    )))));
  }
}
