import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../shared/choice_sheet.dart';
import 'screen_feature.dart';
import 'screen_shell.dart';

/// The way from the first screen to this one, under the title of every control
/// screen. Each step leads back to its screen.
final class PathScreens extends ScreenFeature {
  const PathScreens(this.shell, {required this.showsSuspended});
  final ScreenShell shell;

  /// The list of active captains also shows the suspended ones.
  final bool Function() showsSuspended;

  @override
  List<Widget> extras(BuildContext context, int screen) {
    final page = ModalRoute.of(context);
    if (page is! PageRoute<void>) return const [];
    final steps = _steps(page, screen);
    // The first screen is where every way begins.
    if (steps.length < 2) return const [];
    final (top, right) = _places[screen] ?? (84.0, 322.0);
    return [
      Positioned(
        top: top,
        left: 20,
        width: right - 20,
        height: 26,
        child: PathLine(
          names: [for (final (name, _) in steps) name],
          onStep: (index) => _open(context, steps[index].$2),
          onHidden: () => _choose(context, steps),
        ),
      ),
    ];
  }

  /// The open screens up to [page]. Coming back to an open screen by another
  /// way ends the round trip, and a page that only answered is not a place.
  List<(String, PageRoute<void>)> _steps(PageRoute<void> page, int screen) {
    final numbers = <int>[], pages = <PageRoute<void>>[];
    for (final open in shell.stack?.upTo(page) ?? [page]) {
      final number = open == page ? screen : int.tryParse((open.settings.name ?? '').split('/').last);
      if (number == null || open != page && _answers.contains(number)) continue;
      final before = numbers.indexOf(number);
      if (before >= 0) {
        numbers.length = before;
        pages.length = before;
      }
      numbers.add(number);
      pages.add(open);
    }
    return [
      for (final (index, number) in numbers.indexed)
        if (_names[number] case final name?)
          (number == 67 && showsSuspended() ? 'الحسابات الموقوفة' : name, pages[index]),
    ];
  }

  void _open(BuildContext context, PageRoute<void> page) {
    if (!shell.here(context) || shell.locked) return;
    FocusScope.of(context).unfocus();
    ScaffoldMessenger.maybeOf(context)?.hideCurrentSnackBar();
    Navigator.of(context).popUntil((route) => route == page || route.isFirst);
  }

  Future<void> _choose(BuildContext context, List<(String, PageRoute<void>)> steps) async {
    if (!shell.here(context)) return;
    final page = await chooseFrom(context, 'العودة إلى', [
      for (final (name, page) in steps.take(steps.length - 1)) (page, name),
    ]);
    if (page != null && context.mounted) _open(context, page);
  }

  /// The top and the right edge of the path where the design has something else
  /// right under the title.
  static const _places = {
    // Inside the card over the map, under the number of captains.
    2: (140.0, 354.0),
    // Under the line that says what the page covers.
    3: (95.0, 322.0),
    5: (99.0, 322.0),
    27: (99.0, 322.0),
    29: (99.0, 322.0),
    45: (98.0, 322.0),
    46: (98.0, 322.0),
    // Over three buttons.
    26: (78.0, 322.0),
  };

  /// Screens that say how something ended.
  static const _answers = {48, 49, 50, 51, 52, 53, 54, 55, 56};

  static const _names = {
    1: 'الرئيسية',
    2: 'الخريطة المباشرة',
    3: 'الرحلات',
    4: 'تفاصيل الرحلة',
    5: 'تعيين كابتن',
    6: 'الكباتن',
    7: 'تفاصيل الكابتن',
    8: 'مراجعة التوثيق',
    9: 'العملاء',
    10: 'تفاصيل العميل',
    11: 'المركبات',
    12: 'المناطق',
    13: 'التسعير',
    14: 'التوزيع',
    15: 'التسويات',
    16: 'المدفوعات',
    17: 'الاسترداد',
    18: 'العروض',
    19: 'الدعم',
    20: 'الأمان',
    21: 'تفاصيل البلاغ',
    22: 'التقارير',
    23: 'الموظفون',
    24: 'سجل التدقيق',
    25: 'الإعدادات',
    26: 'المزيد',
    27: 'التحليلات',
    28: 'المالية',
    29: 'توقع الطلب',
    30: 'تعديل التسعير',
    31: 'تعديل التوزيع',
    32: 'بيانات العرض',
    33: 'اعتماد تسوية',
    34: 'رد المبلغ',
    35: 'موظف جديد',
    36: 'تصفية التقرير',
    37: 'بيانات المنطقة',
    39: 'حالة الحساب',
    40: 'إدارة الرحلة',
    41: 'تفاصيل التذكرة',
    42: 'مراجعة عملية',
    43: 'المطابقة',
    44: 'الصلاحيات',
    45: 'تقرير الرحلات',
    46: 'تقرير الإيرادات',
    47: 'حالة النظام',
    48: 'المراجعة والاعتماد',
    49: 'تم الحفظ',
    50: 'صلاحية غير كافية',
    51: 'تعارض تعديل',
    52: 'فشل التصدير',
    53: 'التصدير جاهز',
    54: 'لا توجد نتائج',
    55: 'تم الاعتماد',
    56: 'بانتظار التأكيد',
    57: 'رفض التوثيق',
    58: 'العمولة',
    59: 'فئة المركبات',
    60: 'إشعار جديد',
    61: 'مراجعة الإشعار',
    62: 'التصفية',
    63: 'قرار البلاغ',
    64: 'إدارة التذكرة',
    65: 'التصفية',
    66: 'سياسات الوصول',
    67: 'الكباتن النشطون',
    68: 'طلبات التسجيل',
    69: 'سجل الرحلة',
    70: 'كشف الحساب',
    71: 'تقرير الكباتن',
    72: 'تقرير العملاء',
    73: 'تقرير المدفوعات',
    74: 'مزود الدفع',
    75: 'تفاصيل الحدث',
  };
}

/// One line of names, the last one in bold. When they do not fit, the ones
/// after the first step give way to three dots that open them all.
class PathLine extends StatelessWidget {
  const PathLine({super.key, required this.names, required this.onStep, required this.onHidden});
  final List<String> names;
  final ValueChanged<int> onStep;
  final VoidCallback onHidden;

  static TextStyle _step(Glass glass) => glass.words(12.3, color: glass.accent);
  static TextStyle _current(Glass glass) => glass.words(12.3, strong: true, color: glass.quiet);
  static const _arrow = 16.0, _home = 18.0;

  double _width(BuildContext context, String text, TextStyle style) {
    final painter = TextPainter(
      text: TextSpan(text: text, style: style),
      textDirection: TextDirection.rtl,
      textScaler: MediaQuery.textScalerOf(context),
      maxLines: 1,
    )..layout();
    final width = painter.width;
    painter.dispose();
    return width.ceilToDouble();
  }

  /// How many steps after the first one do not fit in [room].
  int _hidden(BuildContext context, double room) {
    final glass = Glass.of(context);
    final widths = [
      for (final (index, name) in names.indexed)
        _width(context, name, index == names.length - 1 ? _current(glass) : _step(glass)) +
            (index == 0 ? _home : _arrow),
    ];
    final dots = _width(context, '•••', _step(glass)) + _arrow;
    var hidden = 0, all = widths.reduce((a, b) => a + b);
    while (hidden < names.length - 2 && all + (hidden == 0 ? 0 : dots) > room) {
      all -= widths[++hidden];
    }
    return hidden;
  }

  @override
  Widget build(BuildContext context) => LayoutBuilder(
    builder: (context, area) {
      final glass = Glass.of(context);
      final hidden = _hidden(context, area.maxWidth), last = names.length - 1;
      return Semantics(
        container: true,
        explicitChildNodes: true,
        label: 'مسار الشاشات',
        child: Row(
          children: [
            _link(glass, names.first, 'العودة إلى ${names.first}', () => onStep(0), icon: Icons.home_outlined),
            if (hidden > 0) ...[_next, _link(glass, '•••', 'عرض المسار كاملًا', onHidden)],
            for (var index = hidden + 1; index < last; index++) ...[
              _next,
              _link(glass, names[index], 'العودة إلى ${names[index]}', () => onStep(index)),
            ],
            _next,
            Flexible(
              child: Semantics(
                label: '${names.last}، الشاشة الحالية',
                excludeSemantics: true,
                child: _text(names.last, _current(glass)),
              ),
            ),
          ],
        ),
      );
    },
  );

  static final _next = ExcludeSemantics(
    child: Builder(
      builder: (context) => Icon(Icons.chevron_right_rounded, size: _arrow, color: Glass.of(context).faint),
    ),
  );

  static Widget _text(String text, TextStyle style) => Builder(
    builder: (context) => RichText(
      text: TextSpan(text: text, style: style),
      textScaler: MediaQuery.textScalerOf(context),
      maxLines: 1,
      overflow: TextOverflow.ellipsis,
    ),
  );

  Widget _link(Glass glass, String text, String label, VoidCallback onTap, {IconData? icon}) => Semantics(
    button: true,
    label: label,
    excludeSemantics: true,
    onTap: onTap,
    child: InkWell(
      onTap: onTap,
      borderRadius: BorderRadius.circular(8),
      child: SizedBox(
        height: double.infinity,
        child: Row(
          mainAxisSize: MainAxisSize.min,
          children: [
            if (icon != null)
              Padding(
                padding: const EdgeInsetsDirectional.only(end: 4),
                child: Icon(icon, size: 14, color: glass.accent),
              ),
            _text(text, _step(glass)),
          ],
        ),
      ),
    ),
  );
}
