import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shared/error_message.dart';
import 'sign_in_extras.dart';

/// What an administrator gives a new colleague to type in place of a password.
final staffActivationCode = RegExp(r'^NQ(-[0-9A-F]{4}){4}$');

/// First sign-in of a staff member: choose a password, then add the authenticator.
class StaffActivationDialog extends StatefulWidget {
  const StaffActivationDialog(this.api, this.email, this.code, {super.key});
  final NuqlaClient api;
  final String email, code;
  @override
  State<StaffActivationDialog> createState() => _StaffActivationDialogState();
}

class _StaffActivationDialogState extends State<StaffActivationDialog> {
  final _password = TextEditingController(), _again = TextEditingController();
  final _againFocus = FocusNode();
  bool _busy = false, _shown = false;
  String? _error, _secret;
  @override
  void dispose() {
    _password.dispose();
    _again.dispose();
    _againFocus.dispose();
    super.dispose();
  }

  Future<void> _send() async {
    if (_password.text.length < 12) {
      setState(() => _error = 'اختر كلمة مرور من 12 حرفًا على الأقل');
      return;
    }
    if (_password.text != _again.text) {
      setState(() => _error = 'كلمتا المرور غير متطابقتين');
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final result = await widget.api.activateStaff(
        body: StaffActivationRequest(email: widget.email, activationCode: widget.code, password: _password.text),
      );
      if (mounted) setState(() => _secret = result.totpSecret);
    } catch (e) {
      if (mounted) setState(() => _error = errorMessage(e));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => Directionality(
    textDirection: TextDirection.rtl,
    child: AlertDialog(
      key: const ValueKey('staff-activation'),
      title: Text(_secret == null ? 'تفعيل الحساب' : 'اربط تطبيق المصادقة'),
      scrollable: true,
      content: Column(
        mainAxisSize: MainAxisSize.min,
        children: _secret == null
            ? [
                TextField(
                  key: const ValueKey('staff-password'),
                  controller: _password,
                  autofocus: true,
                  textInputAction: TextInputAction.next,
                  onSubmitted: (_) => _againFocus.requestFocus(),
                  obscureText: !_shown,
                  enableSuggestions: false,
                  autocorrect: false,
                  keyboardType: TextInputType.visiblePassword,
                  autofillHints: const [AutofillHints.newPassword],
                  enabled: !_busy,
                  maxLength: 256,
                  decoration: InputDecoration(
                    labelText: 'كلمة مرور جديدة',
                    helperText: '12 حرفًا على الأقل',
                    suffixIcon: RevealButton(
                      key: const ValueKey('staff-password-reveal'),
                      shown: _shown,
                      onChanged: (shown) => setState(() => _shown = shown),
                    ),
                  ),
                ),
                TextField(
                  key: const ValueKey('staff-password-again'),
                  controller: _again,
                  focusNode: _againFocus,
                  onSubmitted: (_) => _busy ? null : _send(),
                  obscureText: !_shown,
                  enableSuggestions: false,
                  autocorrect: false,
                  keyboardType: TextInputType.visiblePassword,
                  autofillHints: const [AutofillHints.newPassword],
                  enabled: !_busy,
                  maxLength: 256,
                  decoration: const InputDecoration(labelText: 'أعد كتابتها'),
                ),
                if (_error != null) Text(_error!, style: TextStyle(color: Theme.of(context).colorScheme.error)),
              ]
            : [
                const Text(
                  'أضف هذا المفتاح في تطبيق مصادقة مثل Google Authenticator، ثم سجّل الدخول بكلمة المرور والرمز الذي يظهر فيه. لن يظهر المفتاح مرة أخرى.',
                ),
                const SizedBox(height: 12),
                SelectableText(
                  _secret!,
                  textDirection: TextDirection.ltr,
                  style: const TextStyle(fontWeight: FontWeight.bold),
                ),
              ],
      ),
      actions: _secret == null
          ? [
              TextButton(onPressed: _busy ? null : () => Navigator.pop(context), child: const Text('إلغاء')),
              FilledButton(
                key: const ValueKey('staff-activate'),
                onPressed: _busy ? null : _send,
                child: Text(_busy ? 'جارٍ التفعيل' : 'تفعيل'),
              ),
            ]
          : [
              TextButton(
                onPressed: () => Clipboard.setData(ClipboardData(text: _secret!)),
                child: const Text('نسخ المفتاح'),
              ),
              FilledButton(
                key: const ValueKey('staff-activation-done'),
                onPressed: () => Navigator.pop(context, true),
                child: const Text('أضفته'),
              ),
            ],
    ),
  );
}
