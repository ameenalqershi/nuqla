import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../payment_operations.dart';

/// A decision about money, shown in full before it is sent.
typedef PaymentReview = ({
  String title,
  String reference,
  String amount,
  String reason,

  /// The screen it returns to.
  int back,
  Future<bool> Function() run,
  String done,
});

/// The last look at any decision about money, on the original control 48.
final class PaymentReviewScreens extends ScreenFeature {
  PaymentReviewScreens(this.shell, this.desk);

  final ScreenShell shell;
  final PaymentOperations desk;
  PaymentReview? _review;

  /// Nothing is sent until control 48 is confirmed.
  void prepare(PaymentReview review) => _review = review;

  @override
  void enter(BuildContext c, int screen) {
    if (screen != 48) _review = null;
  }

  @override
  Widget? value(String key, Text original) =>
      _review == null || !key.startsWith('control-confirm-') ? null : fittedText(original, _text(key));

  String _text(String key) => switch (key) {
    'control-confirm-operation' => desk.busy ? 'جارٍ التنفيذ' : _review?.title ?? '—',
    'control-confirm-reference' => _review?.reference ?? '—',
    'control-confirm-amount-label' => 'المبلغ',
    'control-confirm-amount' => _review?.amount ?? '—',
    'control-confirm-reason' => _review?.reason ?? '—',
    _ => '—',
  };

  @override
  Set<int>? get pressScreens => const {48};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async =>
      action.target == null || _review == null ? null : _confirm(c);

  Future<bool> _confirm(BuildContext c) async {
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    final review = _review!;
    final done = await review.run();
    if (!c.mounted || !shell.here(c)) return true;
    if (!done) {
      shell.notice(c, desk.error ?? 'تعذر تنفيذ الإجراء');
      return true;
    }
    _review = null;
    shell.notice(c, review.done);
    final navigator = Navigator.of(c);
    navigator.popUntil((r) => r.isFirst || r.settings.name == '/screen/${review.back}');
    // The provider still has to answer, so nothing here says the money is back yet.
    if (review.back == 17 && desk.refund?.status == 'approved') {
      navigator.pushNamed('/screen/56');
    } else if (review.back != 43) {
      navigator.pushReplacementNamed('/screen/${review.back}');
    }
    return true;
  }
}
