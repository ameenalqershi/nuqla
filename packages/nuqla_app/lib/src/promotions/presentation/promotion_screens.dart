import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/change_confirmation.dart';
import '../promotion_desk.dart';
import '../../shared/numbers.dart';
import '../../shared/yemen_time.dart';
import '../../shared/choice_sheet.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';

const _months = [
  'يناير',
  'فبراير',
  'مارس',
  'أبريل',
  'مايو',
  'يونيو',
  'يوليو',
  'أغسطس',
  'سبتمبر',
  'أكتوبر',
  'نوفمبر',
  'ديسمبر',
];
const _kinds = [
  (('percentage', 'all'), 'نسبة مئوية'),
  (('percentage', 'firstTrip'), 'نسبة مئوية لأول رحلة'),
  (('fixed', 'all'), 'مبلغ ثابت'),
  (('fixed', 'firstTrip'), 'مبلغ ثابت لأول رحلة'),
];
String _riyals(Money m) => '${plainNumber(m.minorUnits, 2)} ر.ي';
String _day(DateTime at) {
  final d = yemenTime(at);
  return '${d.day} ${_months[d.month - 1]}${d.year == yemenTime(DateTime.now()).year ? '' : ' ${d.year}'}';
}

/// The last day the offer still works, in Yemen.
String _lastDay(DateTime validTo) => _day(validTo.subtract(const Duration(microseconds: 1)));
String _discount(int? basisPoints, Money? amount, String eligibility) =>
    'خصم ${basisPoints == null ? _riyals(amount!) : '${plainNumber(basisPoints, 2)}%'}${eligibility == 'firstTrip' ? ' لأول رحلة' : ''}';
String _offer(Promotion p) => _discount(p.discountBasisPoints, p.discountAmount, p.eligibility);
String _state(Promotion p) {
  final now = DateTime.now().toUtc();
  return !p.validTo.isAfter(now)
      ? 'منتهٍ'
      : !p.enabled
      ? 'موقوف'
      : p.validFrom.isAfter(now)
      ? 'مجدول'
      : 'نشط';
}

/// Offers on the original rider 19, 27, 28 and 40, captain 13 and control 18 and 32.
final class PromotionScreens extends ScreenFeature {
  PromotionScreens(this.shell, this.desk, {this.openLink});

  final ScreenShell shell;
  final PromotionDesk desk;
  final Future<bool> Function(Uri link)? openLink;
  static const _rows = {'control-18-fig-19:2310': 0, 'control-18-fig-19:2312': 1, 'control-18-fig-19:2314': 2};
  int _offset = 0;
  // The offer being written on control 32.
  Promotion? _editing;
  (String, String) _kind = _kinds.first.$1;
  DateTime? _end;

  bool get _percentage => _kind.$1 == 'percentage';
  Promotion? _row(int index) => _offset + index < desk.offers.length ? desk.offers[_offset + index] : null;
  String get _waiting => desk.busy ? 'جارٍ التحميل' : 'غير متاح';

  String _tier(CaptainPerformance? p) {
    final name = const {'bronze': 'برونزي', 'silver': 'فضي', 'gold': 'ذهبي', 'platinum': 'بلاتيني'}[p?.tier];
    if (name == null) return desk.loaded ? 'غير متاح الآن' : _waiting;
    return p!.nextTierTrips == null ? '$name • أعلى مستوى' : '$name • ⁦${p.tierTrips} / ${p.nextTierTrips}⁩ رحلة';
  }

  @override
  void enter(BuildContext c, int screen) {
    Future<void> show(Future<bool> work) async {
      if (!await work && c.mounted && shell.here(c) && desk.error != null) shell.notice(c, desk.error!);
    }

    switch ((shell.role, screen)) {
      case ('rider', 27 || 40):
        show(desk.loadOffers());
      case ('rider', 28):
        show(desk.loadInvitation());
      case ('rider', 19):
        shell.field('promo-code').text = desk.code ?? '';
      case ('captain', 13):
        show(desk.loadGoal());
      case ('control', 18):
        _offset = 0;
        show(desk.loadOffers());
    }
  }

  @override
  Widget? value(String key, Text original) {
    if (!(key.startsWith('promo-'))) return null;
    final free = !desk.busy;
    switch (key) {
      case 'promo-code':
        return shell.input(
          key,
          original,
          length: 24,
          keyboard: TextInputType.visiblePassword,
          hint: 'اكتب الرمز',
          enabled: free,
        );
      case 'promo-value':
        return shell.input(
          key,
          original,
          length: 9,
          keyboard: const TextInputType.numberWithOptions(decimal: true),
          hint: _percentage ? 'نسبة الخصم من 100' : 'المبلغ بالريال',
          enabled: free,
        );
      case 'promo-max' when _percentage:
        return shell.input(
          key,
          original,
          length: 9,
          keyboard: const TextInputType.numberWithOptions(decimal: true),
          hint: 'بالريال، أو اتركه دون حد',
          enabled: free,
        );
    }
    final shown = text(key), right = original.textAlign == TextAlign.center ? Alignment.center : Alignment.centerRight;
    return FittedBox(
      fit: BoxFit.scaleDown,
      alignment: right,
      child: Text(
        shown,
        style: original.style,
        // Sample amounts and codes were Latin.
        textDirection: shown.contains(RegExp('[؀-ۿ]')) ? TextDirection.rtl : original.textDirection,
        textAlign: original.textAlign,
        textHeightBehavior: original.textHeightBehavior,
        maxLines: 1,
      ),
    );
  }

  String text(String key) {
    final goal = desk.goal;
    if (key.startsWith('promo-row-')) {
      final p = _row(int.parse(key.split('-').last)), first = key.endsWith('-0');
      if (p == null) {
        if (!first) return '';
        return key.startsWith('promo-row-code')
            ? desk.loaded
                  ? 'لا توجد عروض بعد'
                  : _waiting
            : desk.loaded
            ? 'أضف أول عرض من الأسفل'
            : '';
      }
      return key.startsWith('promo-row-code') ? p.code : '${_offer(p)} • ${_state(p)}';
    }
    return switch (key) {
      'promo-offers' =>
        !desk.loaded
            ? _waiting
            : desk.offers.isEmpty
            ? 'لا توجد خصومات حاليًا'
            : 'الخصومات المتاحة: ${desk.offers.length}',
      'promo-entry' => desk.code == null ? 'استخدم رمزًا ترويجيًا' : 'مُطبّق على رحلتك القادمة: ⁦${desk.code}⁩',
      'promo-empty-title' => !desk.loaded ? _waiting : 'لا توجد قسائم حالياً',
      'promo-empty-body' => 'ستظهر العروض المتاحة هنا',
      'promo-invite' => desk.invitation == null ? _waiting : 'رمز دعوتك ⁦${desk.invitation!.code}⁩',
      'promo-goal-title' => goal == null ? 'هدف الأسبوع' : 'هدف الأسبوع • حتى ${_lastDay(goal.expiresAt)}',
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
            ? 'تحققت • ${_riyals(goal.reward)} تُخصم من عمولتك'
            : _riyals(goal.reward),
      'promo-tier' => _tier(desk.performance),
      'promo-kind' => _kinds.firstWhere((k) => k.$1 == _kind).$2,
      'promo-max' => 'للنسبة المئوية فقط',
      'promo-end' => _end == null ? 'اختر آخر يوم للعرض' : _lastDay(_end!),
      'promo-submit' =>
        desk.busy
            ? 'جارٍ الحفظ'
            : _editing == null
            ? 'نشر العرض'
            : 'حفظ العرض',
      _ => '—',
    };
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> original) => switch ((shell.role, screen.number)) {
    ('control', 18) => [
      for (final a in original)
        if (_rows[a.id] case final index?) ...[
          if (_row(index) case final p?) ScreenAction(a.id, p.code, a.rect, a.target, visible: a.visible),
        ] else
          a,
    ],
    ('control', 32) => [
      ...original,
      const ScreenAction('promo-kind', 'نوع الخصم', Rect.fromLTWH(20, 216, 350, 75), 32),
      const ScreenAction('promo-end', 'انتهاء العرض', Rect.fromLTWH(20, 489, 350, 75), 32),
    ],
    _ => original,
  };

  /// Three offers at a time.
  @override
  bool swipe(BuildContext c, int screen, double velocity) {
    if (shell.role != 'control' || screen != 18) return false;
    if (velocity.abs() < 100) return true;
    final to = _offset + (velocity < 0 ? 3 : -3);
    if (to >= 0 && to < desk.offers.length) {
      _offset = to;
      desk.notify();
    }
    return true;
  }

  /// Null when the press belongs to another feature, false to open the original target.
  @override
  Set<int>? get pressScreens => switch (shell.role) {
    'rider' => const {8, 19, 27, 28, 31, 40, 58},
    'captain' => const {11, 19},
    _ => const {18, 26, 32},
  };

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final t = action.target;
    switch ((shell.role, screen, t)) {
      case ('rider', 8 || 31 || 58, 27) || ('rider', 8 || 27, 28) || ('rider', 27 || 40, 19):
        return false;
      case ('rider', 27, 40):
        return _offers(c);
      case ('rider', 19, 27):
        await _apply(c);
        return true;
      case ('rider', 28, _) when action.notice != null:
        await _invite(c);
        return true;
      case ('captain', 11 || 19, 13):
        return false;
      case ('control', 26, 18):
        if (desk.canRead) return false;
        shell.notice(c, 'ليست لديك صلاحية عرض العروض');
        return true;
      case ('control', 18, 32):
        return _open(c, action);
      case ('control', 32, _) when t != null:
        await _edit(c, action);
        return true;
      default:
        return null;
    }
  }

  Future<bool> _offers(BuildContext c) async {
    if (desk.busy) return true;
    if (!desk.loaded && !await desk.loadOffers()) {
      if (c.mounted && shell.here(c)) shell.notice(c, desk.error ?? 'العروض غير متاحة');
      return true;
    }
    if (!c.mounted || !shell.here(c)) return true;
    if (desk.offers.isEmpty) return false;
    final picked = await chooseFrom(c, 'القسائم المتاحة', [
      for (final p in desk.offers)
        (
          p,
          [
            p.code,
            _offer(p),
            if (p.maximumDiscount != null) 'بحد أقصى ${_riyals(p.maximumDiscount!)}',
            'حتى ${_lastDay(p.validTo)}',
          ].join(' • '),
        ),
    ]);
    if (picked == null || !c.mounted || !shell.here(c)) return true;
    final done = await desk.apply(picked.code);
    if (c.mounted && shell.here(c)) shell.notice(c, done ? _applied : desk.error ?? 'تعذر التحقق من الرمز');
    return true;
  }

  static const _applied = 'طُبّق الرمز. سترى السعر بعد الخصم عند اختيار رحلتك.';

  Future<void> _apply(BuildContext c) async {
    if (desk.busy) return;
    final typed = shell.field('promo-code').text.trim().toUpperCase();
    if (typed.isEmpty) {
      if (desk.code == null) {
        shell.notice(c, 'اكتب رمز الخصم');
        return;
      }
      desk.forget();
    } else if (!await desk.apply(typed)) {
      if (c.mounted && shell.here(c)) shell.notice(c, desk.error ?? 'تعذر التحقق من الرمز');
      return;
    }
    if (!c.mounted || !shell.here(c)) return;
    final navigator = Navigator.of(c);
    var landed = false;
    navigator.popUntil((r) => (landed = r.settings.name == '/screen/27') || r.isFirst);
    if (!landed) navigator.pushNamed('/screen/27');
    shell.notice(navigator.context, desk.code == null ? 'أُزيل رمز الخصم' : _applied);
  }

  Future<void> _invite(BuildContext c) async {
    if (desk.busy) return;
    if (desk.invitation == null && !await desk.loadInvitation()) {
      if (c.mounted && shell.here(c)) shell.notice(c, desk.error ?? 'رابط الدعوة غير متاح');
      return;
    }
    if (!c.mounted || !shell.here(c)) return;
    final link = desk.invitation!.shareUrl;
    final way = await chooseFrom(c, 'مشاركة الدعوة', [
      if (openLink != null) ('whatsapp', 'واتساب'),
      ('copy', 'نسخ الرابط'),
    ]);
    if (way == null || !c.mounted || !shell.here(c)) return;
    if (way == 'whatsapp' &&
        await openLink!(Uri.parse('https://wa.me/?text=${Uri.encodeComponent('جرّب نقلة في رحلتك القادمة: $link')}')))
      return;
    await Clipboard.setData(ClipboardData(text: link));
    if (c.mounted && shell.here(c))
      shell.notice(c, way == 'copy' ? 'نُسخ رابط الدعوة' : 'تعذر فتح واتساب، فنسخنا الرابط لتلصقه بنفسك');
  }

  PromotionInput _input(Promotion p, {required bool enabled}) => PromotionInput(
    code: p.code,
    title: p.title,
    discountKind: p.discountKind,
    eligibility: p.eligibility,
    discountBasisPoints: p.discountBasisPoints,
    discountAmount: p.discountAmount,
    maximumDiscount: p.maximumDiscount,
    validFrom: p.validFrom,
    validTo: p.validTo,
    enabled: enabled,
  );

  void _fill(Promotion? p) {
    _editing = p;
    _kind = p == null ? _kinds.first.$1 : (p.discountKind, p.eligibility);
    _end = p?.validTo;
    shell.field('promo-code').text = p?.code ?? '';
    shell.field('promo-value').text = p == null
        ? ''
        : plainNumber(p.discountBasisPoints ?? p.discountAmount!.minorUnits, 2);
    shell.field('promo-max').text = p?.maximumDiscount == null ? '' : plainNumber(p!.maximumDiscount!.minorUnits, 2);
  }

  Future<bool> _open(BuildContext c, ScreenAction action) async {
    if (desk.busy) return true;
    final index = _rows[action.id];
    if (index == null) {
      if (!desk.canCreate) {
        shell.notice(c, 'ليست لديك صلاحية إضافة عرض');
        return true;
      }
      _fill(null);
      return false;
    }
    final p = _row(index);
    if (p == null) return true;
    if (!desk.canUpdate) {
      shell.notice(c, 'ليست لديك صلاحية تعديل العروض');
      return true;
    }
    final ended = !p.validTo.isAfter(DateTime.now().toUtc());
    final answer = await chooseFrom(c, '${p.code} • ${_offer(p)}', [
      ('edit', ended ? 'تعديل العرض وتمديده' : 'تعديل العرض'),
      if (!ended) ('toggle', p.enabled ? 'إيقاف العرض' : 'تفعيل العرض'),
    ]);
    if (answer == null || !c.mounted || !shell.here(c)) return true;
    if (answer == 'edit') {
      _fill(p);
      return false;
    }
    final sure = await confirmChange(
      c,
      p.enabled ? 'إيقاف ${p.code}' : 'تفعيل ${p.code}',
      [
        p.enabled
            ? 'لن يقبل الرمز في أي حجز جديد. الرحلات المحجوزة به تحتفظ بخصمها.'
            : 'سيظهر العرض للركاب ويُقبل في الحجوزات الجديدة.',
      ],
      [('toggle', p.enabled ? 'إيقاف' : 'تفعيل')],
    );
    if (sure == null || !c.mounted || !shell.here(c)) return true;
    final done = await desk.save(_input(p, enabled: !p.enabled), editing: p);
    if (c.mounted && shell.here(c))
      shell.notice(
        c,
        done
            ? p.enabled
                  ? 'أُوقف العرض'
                  : 'فُعّل العرض'
            : desk.error ?? 'تعذر حفظ العرض',
      );
    return true;
  }

  Future<void> _edit(BuildContext c, ScreenAction action) async {
    if (desk.busy) return;
    if (action.id == 'promo-kind') {
      final kind = await chooseFrom(c, 'نوع الخصم', _kinds);
      if (kind != null && kind != _kind) {
        _kind = kind;
        desk.notify();
      }
      return;
    }
    if (action.id == 'promo-end') {
      final now = yemenTime(DateTime.now()), today = DateTime(now.year, now.month, now.day);
      final set = _end == null ? null : yemenTime(_end!.subtract(const Duration(microseconds: 1)));
      final shown = set == null ? today : DateTime(set.year, set.month, set.day);
      final day = await showDatePicker(
        context: c,
        firstDate: today,
        lastDate: DateTime(today.year + 2, today.month, today.day),
        initialDate: shown.isBefore(today) ? today : shown,
        helpText: 'آخر يوم للعرض',
      );
      // The offer works until that day ends in Yemen.
      if (day != null) {
        _end = DateTime.utc(day.year, day.month, day.day + 1).subtract(const Duration(hours: 3));
        desk.notify();
      }
      return;
    }
    final code = shell.field('promo-code').text.trim().toUpperCase(),
        amount = scaledNumber(shell.field('promo-value').text, 2);
    final limitText = shell.field('promo-max').text.trim(), limit = scaledNumber(limitText, 2);
    final wrong = !RegExp(r'^[A-Z0-9]{3,24}$').hasMatch(code)
        ? 'اكتب رمزًا من 3 إلى 24 حرفًا إنجليزيًا أو رقمًا'
        : amount == null || amount < 1 || _percentage && amount > 10000
        ? _percentage
              ? 'اكتب نسبة خصم بين 0.01 و100'
              : 'اكتب مبلغ الخصم بالريال'
        : _percentage && limitText.isNotEmpty && (limit == null || limit < 1)
        ? 'اكتب الحد الأقصى بالريال أو اتركه فارغًا'
        : _end == null || !_end!.isAfter(DateTime.now().toUtc())
        ? 'اختر آخر يوم للعرض'
        : null;
    if (wrong != null) {
      shell.notice(c, wrong);
      return;
    }
    final editing = _editing, basis = _percentage ? amount : null;
    final fixed = _percentage ? null : Money(minorUnits: amount!, currency: 'YER');
    final most = _percentage && limitText.isNotEmpty ? Money(minorUnits: limit!, currency: 'YER') : null;
    final title = _discount(basis, fixed, _kind.$2);
    final input = PromotionInput(
      code: code,
      title: title,
      discountKind: _kind.$1,
      eligibility: _kind.$2,
      discountBasisPoints: basis,
      discountAmount: fixed,
      maximumDiscount: most,
      validFrom: editing?.validFrom ?? DateTime.now().toUtc(),
      validTo: _end!,
      enabled: editing?.enabled ?? true,
    );
    final sure = await confirmChange(
      c,
      editing == null ? 'نشر العرض $code' : 'حفظ العرض $code',
      [
        title,
        if (_percentage) most == null ? 'دون حد أقصى للخصم' : 'الحد الأقصى للخصم ${_riyals(most)}',
        'آخر يوم ${_lastDay(_end!)}',
        'تتحمل نقلة الخصم، ويحصل الكابتن على صافي الأجرة كاملًا.',
      ],
      [('publish', editing == null ? 'نشر' : 'حفظ')],
    );
    if (sure == null || !c.mounted || !shell.here(c)) return;
    final done = await desk.save(input, editing: editing);
    if (!c.mounted || !shell.here(c)) return;
    if (!done) {
      shell.notice(c, desk.error ?? 'تعذر حفظ العرض');
      return;
    }
    final navigator = Navigator.of(c)..pop();
    shell.notice(navigator.context, editing == null ? 'نُشر العرض $code' : 'حُفظ العرض $code');
  }
}
