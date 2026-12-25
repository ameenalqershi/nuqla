import 'dart:math';
import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:flutter/services.dart';
import 'src/button_names.dart';
import 'src/screen_finish.dart';
import 'src/screen_places.dart';
import 'src/screen_stack.dart';

export 'src/screen_stack.dart';

/// Runtime adapter for the original generated design, not a replacement screen.
abstract class DesignRuntime extends ChangeNotifier {
  Widget value(String key, Text original);
  double? metric(String key) => null;
  Widget mapSlot(BuildContext context, String key, Container original) =>
      original;

  /// The icon beside a live row; null keeps the drawn one.
  IconData? rowIcon(String key) => null;

  /// Live controls that the export has no drawing for, each a [Positioned] on
  /// the 390 by 844 screen.
  List<Widget> extras(BuildContext context, int screen) => const [];
  Future<bool> activate(BuildContext context, int screen, ScreenAction action);
  void enter(BuildContext context, int screen) {}

  /// The screen is in front again because the page above it closed.
  void resume(BuildContext context, int screen) {}

  /// Tells the open screens when a page above them closes.
  final pages = ScreenStack();
  void longPress(BuildContext context, int screen, ScreenAction action) {}
  void swipe(BuildContext context, int screen, double velocity) {}

  /// A row or button that the design draws was pressed while it does nothing.
  /// [shown] is what it says now, from top to bottom.
  void unavailable(BuildContext context, int screen, ScreenAction action, List<String> shown) {}
  List<ScreenAction> actions(ScreenSpec screen) => screen.actions;
}

class _DesignScope extends InheritedWidget {
  const _DesignScope({
    required this.runtime,
    required this.slots,
    required super.child,
  });
  final DesignRuntime runtime;

  /// The slot that shows each sample text of this screen.
  final Map<String, String> slots;
  static DesignRuntime? of(BuildContext context) =>
      context.dependOnInheritedWidgetOfExactType<_DesignScope>()?.runtime;
  @override
  bool updateShouldNotify(_DesignScope oldWidget) => true;
}

/// Retains exactly the Figma text widget in preview; runtime can supply a
/// value or editable control in the same bounds and typography.
class DesignText extends StatelessWidget {
  const DesignText(
    this.binding,
    this.data, {
    super.key,
    this.textDirection,
    this.textAlign,
    this.textHeightBehavior,
    this.style,
  });
  final String binding;
  final String data;
  final TextDirection? textDirection;
  final TextAlign? textAlign;
  final TextHeightBehavior? textHeightBehavior;
  final TextStyle? style;
  @override
  Widget build(BuildContext context) {
    final original = Text(
      data,
      textDirection: textDirection,
      textAlign: textAlign,
      textHeightBehavior: textHeightBehavior,
      style: style,
    );
    final scope = context.dependOnInheritedWidgetOfExactType<_DesignScope>();
    if (scope == null) return original;
    scope.slots[data] = binding;
    return scope.runtime.value(binding, original);
  }
}

/// A short message over the screen. Touches pass through it, so it never keeps
/// a person from the button it happens to cover.
class NoticeBar extends SnackBar {
  NoticeBar({required this.text, super.animation, super.key})
    : super(content: Text(text));
  final String text;

  @override
  SnackBar withAnimation(Animation<double> newAnimation, {Key? fallbackKey}) =>
      NoticeBar(text: text, animation: newAnimation, key: key ?? fallbackKey);

  @override
  State<SnackBar> createState() => _NoticeBarState();
}

class _NoticeBarState extends State<SnackBar> {
  @override
  Widget build(BuildContext context) => IgnorePointer(
    child: SnackBar(content: widget.content, animation: widget.animation),
  );
}

/// The exact original map artwork remains the preview child. A runtime
/// may replace only that existing map rectangle with real geography.
class DesignMapSlot extends StatelessWidget {
  const DesignMapSlot(this.binding, {super.key, required this.child});
  final String binding;
  final Container child;
  @override
  Widget build(BuildContext context) =>
      _DesignScope.of(context)?.mapSlot(context, binding, child) ?? child;
}

/// The icon drawn beside a row of a list. The design drew each one for its
/// sample row; a live row may need another in the same place and colour.
class DesignIconSlot extends StatelessWidget {
  const DesignIconSlot(this.binding, {super.key, required this.child});
  final String binding;
  final Container child;
  @override
  Widget build(BuildContext context) {
    final icon = _DesignScope.of(context)?.rowIcon(binding);
    return icon == null
        ? child
        : Icon(icon, size: 22, color: const Color(0xFF006F79));
  }
}

/// A numeric binding on an original chart bar. In review mode the exact
/// original Container is returned. Runtime preserves the original width,
/// color, radius and bottom baseline while using the actual measured height.
class DesignMetricBar extends StatelessWidget {
  const DesignMetricBar(
    this.binding,
    this.previewHeight, {
    super.key,
    required this.child,
  });
  final String binding;
  final double previewHeight;
  final Container child;

  @override
  Widget build(BuildContext context) {
    final runtime = _DesignScope.of(context);
    if (runtime == null) return child;
    final ratio = runtime.metric(binding);
    final width = child.constraints!.maxWidth;
    final height = ratio == null || !ratio.isFinite
        ? 0.0
        : ratio.clamp(0.0, 1.0).toDouble() * 105.0;
    return SizedBox(
      width: width,
      height: previewHeight,
      child: OverflowBox(
        alignment: Alignment.bottomCenter,
        minHeight: height,
        maxHeight: height,
        child: DecoratedBox(
          key: ValueKey(binding),
          decoration: child.decoration!,
          child: SizedBox(width: width, height: height),
        ),
      ),
    );
  }
}

/// Design-space navigation, independent of the generated Figma widgets.
class ScreenAction {
  const ScreenAction(
    this.id,
    this.label,
    this.rect,
    this.target, {
    this.visible = false,
    this.notice,
    this.selection,
  });
  final String id;
  final String label;
  final Rect rect;

  /// Null means navigate back; all other values are registered screen IDs.
  final int? target;
  final bool visible;
  final String? notice;
  final String? selection;
}

class ScreenSpec {
  const ScreenSpec(this.number, this.title, this.builder, this.actions);
  final int number;
  final String title;
  final Widget Function() builder;
  final List<ScreenAction> actions;
}

class NuqlaNavigationApp extends StatelessWidget {
  const NuqlaNavigationApp({
    super.key,
    required this.role,
    required this.screens,
    required this.start,
    this.initialScreen,
    this.runtime,
    this.reviewMode = const bool.fromEnvironment(
      'NUQLA_REVIEW_MODE',
      defaultValue: false,
    ),
  });
  final String role;
  final Map<int, ScreenSpec> screens;
  final int start;
  final int? initialScreen;
  final DesignRuntime? runtime;
  final bool reviewMode;

  @override
  Widget build(BuildContext context) => MaterialApp(
    title: 'NUQLA $role',
    debugShowCheckedModeBanner: false,
    // The words Flutter adds itself: copy and paste, calendars, and what a screen reader says.
    locale: const Locale('ar'),
    supportedLocales: const [Locale('ar')],
    localizationsDelegates: GlobalMaterialLocalizations.delegates,
    theme: ThemeData(
      fontFamily: 'Tajawal',
      colorScheme: ColorScheme.fromSeed(seedColor: const Color(0xFF00B59E)),
      splashFactory: InkRipple.splashFactory,
      // What the design does not draw itself: messages, questions and choices, in its colours and corners.
      snackBarTheme: SnackBarThemeData(
        behavior: SnackBarBehavior.floating,
        // Above the main button that most screens keep at the bottom.
        insetPadding: const EdgeInsets.fromLTRB(16, 5, 16, 100),
        backgroundColor: const Color(0xFF0B1B3B),
        contentTextStyle: const TextStyle(
          fontFamily: 'Tajawal',
          fontSize: 14,
          fontWeight: FontWeight.w500,
          color: Colors.white,
        ),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16)),
      ),
      dialogTheme: DialogThemeData(
        backgroundColor: Colors.white,
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(22)),
      ),
      datePickerTheme: const DatePickerThemeData(backgroundColor: Colors.white),
      bottomSheetTheme: const BottomSheetThemeData(
        backgroundColor: Colors.white,
        showDragHandle: true,
        dragHandleColor: Color(0xFFB8C7D1),
        clipBehavior: Clip.antiAlias,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.vertical(top: Radius.circular(28)),
        ),
      ),
    ),
    builder: (_, child) =>
        Directionality(textDirection: TextDirection.rtl, child: child!),
    navigatorObservers: [?runtime?.pages],
    initialRoute: '/screen/${initialScreen ?? start}',
    onGenerateInitialRoutes: (name) => [_routeForName(name)],
    onGenerateRoute: _route,
  );

  Route<dynamic> _route(RouteSettings settings) =>
      _routeForName(settings.name ?? '/screen/$start');
  Route<dynamic> _routeForName(String name) {
    final id = int.tryParse(name.split('/').last);
    final screen = screens[id] ?? screens[start]!;
    return PageRouteBuilder<void>(
      settings: RouteSettings(name: '/screen/${screen.number}'),
      transitionDuration: const Duration(milliseconds: 180),
      reverseTransitionDuration: const Duration(milliseconds: 180),
      pageBuilder: (_, _, _) => _ScreenView(
        screen: screen,
        screens: screens,
        role: role,
        start: start,
        reviewMode: reviewMode,
        runtime: runtime,
      ),
      transitionsBuilder: (context, animation, _, child) {
        final faded = FadeTransition(opacity: animation, child: child);
        if (MediaQuery.disableAnimationsOf(context)) return faded;
        // Arabic reads from the right, so the next page comes from the left.
        return SlideTransition(
          position: Tween(begin: const Offset(-.06, 0), end: Offset.zero)
              .animate(
                CurvedAnimation(parent: animation, curve: Curves.easeOutCubic),
              ),
          child: faded,
        );
      },
    );
  }
}

class _ScreenView extends StatefulWidget {
  const _ScreenView({
    required this.screen,
    required this.screens,
    required this.role,
    required this.start,
    required this.reviewMode,
    required this.runtime,
  });
  final ScreenSpec screen;
  final Map<int, ScreenSpec> screens;
  final String role;
  final int start;
  final bool reviewMode;
  final DesignRuntime? runtime;

  @override
  State<_ScreenView> createState() => _ScreenViewState();
}

class _ScreenViewState extends State<_ScreenView> with RouteAware {
  ScreenSpec get screen => widget.screen;
  Map<int, ScreenSpec> get screens => widget.screens;
  int get start => widget.start;
  bool get reviewMode => widget.reviewMode;
  final Map<String, String> _selected = {};
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted) widget.runtime?.enter(context, screen.number);
    });
  }

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (ModalRoute.of(context) case final PageRoute<void> page) {
      widget.runtime?.pages.subscribe(this, page);
    }
  }

  @override
  void didPopNext() => widget.runtime?.resume(context, screen.number);

  @override
  void dispose() {
    widget.runtime?.pages.unsubscribe(this);
    super.dispose();
  }

  Future<void> _activate(BuildContext context, ScreenAction action) async {
    final runtime = widget.runtime;
    if (runtime != null &&
        await runtime.activate(context, screen.number, action))
      return;
    if (!context.mounted) return;
    if (action.selection != null) {
      setState(() => _selected[action.selection!] = action.id);
      return;
    }
    if (action.notice != null) {
      ScaffoldMessenger.of(
        context,
      ).showSnackBar(NoticeBar(text: action.notice!));
      if (action.target == null) return;
    }
    _navigate(context, action.target);
  }

  void _navigate(BuildContext context, int? target) {
    final navigator = Navigator.of(context);
    if (target == null) {
      if (navigator.canPop()) navigator.pop();
      return;
    }
    if (target == screen.number || !screens.containsKey(target)) return;
    // Returning to the entry screen resets the preview stack.
    if (target == start) {
      navigator.pushNamedAndRemoveUntil('/screen/$target', (_) => false);
    } else {
      navigator.pushNamed('/screen/$target');
    }
  }

  Future<void> _review(BuildContext context) async {
    final target = await showModalBottomSheet<int>(
      context: context,
      isScrollControlled: true,
      builder: (ctx) => SafeArea(
        child: SizedBox(
          height: MediaQuery.sizeOf(ctx).height * .8,
          child: Column(
            children: [
              const ListTile(
                title: Text('فهرس المعاينة التجريبية'),
                subtitle: Text('بيانات وحالات محاكاة، دون تنفيذ عمليات حقيقية'),
              ),
              Expanded(
                child: ListView(
                  children: [
                    for (final item in screens.values)
                      ListTile(
                        key: ValueKey('review-${item.number}'),
                        title: Text('${item.number} — ${item.title}'),
                        onTap: () => Navigator.pop(ctx, item.number),
                      ),
                  ],
                ),
              ),
            ],
          ),
        ),
      ),
    );
    // QA browsing replaces the current preview instead of retaining every screen.
    if (context.mounted &&
        target != null &&
        target != screen.number &&
        screens.containsKey(target)) {
      Navigator.of(context).pushReplacementNamed('/screen/$target');
    }
  }

  @override
  Widget build(BuildContext context) {
    final runtime = widget.runtime;
    if (runtime == null) return _build(context);
    return ListenableBuilder(
      listenable: runtime,
      builder: (_, _) => _build(context),
    );
  }

  /// The design leaves its top 40 points to the phone's status bar, so a page with live data starts behind it.
  Widget _build(BuildContext context) {
    final live = widget.runtime != null;
    final darkTop = _darkTop.contains('${widget.role} ${screen.number}');
    return AnnotatedRegion<SystemUiOverlayStyle>(
      value: (darkTop ? SystemUiOverlayStyle.light : SystemUiOverlayStyle.dark)
          .copyWith(statusBarColor: Colors.transparent),
      child: _page(
        context,
        widget.runtime?.actions(screen) ?? screen.actions,
        top: !live || MediaQuery.paddingOf(context).top > 44,
        alignment: live ? Alignment.topCenter : Alignment.center,
      ),
    );
  }

  /// The scale a live screen had while no keyboard was open.
  double? _restScale;

  /// A live screen keeps the scale it had before the keyboard opened and scrolls above it instead,
  /// so a field keeps its size, its place and its focus, and Flutter brings it into view. Preview
  /// keeps the design fitted exactly as drawn.
  Widget _fitted(BuildContext context, Alignment alignment, Widget design) {
    if (widget.runtime == null)
      return Align(alignment: alignment, child: design);
    final keyboard = MediaQuery.viewInsetsOf(context).bottom;
    return LayoutBuilder(
      builder: (_, area) {
        final scale = keyboard > 0
            ? (_restScale ??
                  min(area.maxWidth / 390, (area.maxHeight + keyboard) / 844))
            : (_restScale = min(area.maxWidth / 390, area.maxHeight / 844));
        return SingleChildScrollView(
          key: const ValueKey('screen-scroll'),
          child: ConstrainedBox(
            constraints: BoxConstraints(
              minWidth: area.maxWidth,
              minHeight: area.maxHeight,
            ),
            child: Align(
              alignment: alignment,
              child: SizedBox(
                width: 390 * scale,
                height: 844 * scale,
                child: design,
              ),
            ),
          ),
        );
      },
    );
  }

  /// The slots of this screen by their sample text; filled while it is built.
  final _slots = <String, String>{};

  /// What a screen reader calls a button. The design named some after a sample
  /// value or as a preview; a live button is named after what it shows now.
  String _label(ScreenAction action) {
    final runtime = widget.runtime, sample = action.label;
    if (runtime == null) return sample;
    // A name given by a feature is already the live one.
    if (!screen.actions.any((x) => x.id == action.id && x.label == sample)) {
      return sample;
    }
    if (drawnButtonNames[action.id] case final drawn?) return drawn;
    final slot = _slots[sample];
    final shown = slot == null
        ? null
        : _textOf(runtime.value(slot, Text(sample)));
    if (shown != null && shown.trim().isNotEmpty) return shown;
    return sample.replaceFirst(RegExp(r'\s*(\(معاينة\)|— معاينة)$'), '');
  }

  static String? _textOf(Widget? shown) => switch (shown) {
    Text(:final data) => data,
    FittedBox(:final child) || Tooltip(:final child) => _textOf(child),
    _ => null,
  };

  Widget _touch(BuildContext context, ScreenAction action) => Material(
    type: MaterialType.transparency,
    child: InkWell(
      key: ValueKey(action.id),
      // The touch spreads inside the corners of the drawn card or button.
      borderRadius: BorderRadius.circular(
        min(16, action.rect.shortestSide / 2),
      ),
      splashColor: const Color(0x2900B59E),
      highlightColor: const Color(0x140B1B3B),
      onTap: () => _activate(context, action),
      onLongPress: widget.runtime == null
          ? null
          : () => widget.runtime!.longPress(context, screen.number, action),
      child: action.visible
          ? _ShownAction(
              label: _label(action),
              icon: widget.runtime == null
                  ? null
                  : placeOf(widget.role, screen.number, action.rect)?.icon,
            )
          : DecoratedBox(
              decoration: BoxDecoration(
                borderRadius: BorderRadius.circular(14),
                border: _selected[action.selection] == action.id
                    ? Border.all(color: const Color(0xFF00B59E), width: 2)
                    : null,
              ),
              child: const SizedBox.expand(),
            ),
    ),
  );

  final _design = GlobalKey();

  /// What the design draws as a button and no feature offers now.
  Iterable<ScreenAction> _quiet(List<ScreenAction> actions) => widget.runtime == null
      ? const []
      : screen.actions.where((x) => (x.target != null || x.notice != null) && !actions.any((a) => a.id == x.id || _shown(a).overlaps(_shown(x))));

  /// The live texts inside [area], from top to bottom.
  List<String> _textsIn(Rect area) {
    final design = _design.currentContext?.findRenderObject();
    if (design is! RenderBox) return const [];
    final found = <(double, String)>[];
    void visit(RenderObject child) {
      if (child is RenderParagraph && child.hasSize) {
        final at = MatrixUtils.transformRect(child.getTransformTo(design), Offset.zero & child.size);
        final text = child.text.toPlainText(includePlaceholders: false).trim();
        // A letter or a word: icons are glyphs of their own fonts.
        if (area.contains(at.center) && RegExp(r'[\p{L}\p{N}]{2}', unicode: true).hasMatch(text)) found.add((at.top, text));
      }
      child.visitChildren(visit);
    }

    design.visitChildren(visit);
    found.sort((a, b) => a.$1.compareTo(b.$1));
    return [for (final (_, text) in found) text];
  }

  double _dragged = 0;

  /// A slow drag and a screen reader's scroll both end without speed, so the
  /// distance speaks for them.
  double _swipeSpeed(double speed) => speed.abs() >= 100 || _dragged.abs() < 60 ? speed : 100 * _dragged.sign;

  Rect _shown(ScreenAction action) => widget.runtime == null
      ? action.rect
      : placed(widget.role, screen.number, action.rect);

  Widget _page(
    BuildContext context,
    List<ScreenAction> actions, {
    required bool top,
    required Alignment alignment,
  }) => Scaffold(
    resizeToAvoidBottomInset: widget.runtime != null,
    key: ValueKey('screen-${screen.number}'),
    backgroundColor: const Color(0xFFF4F8FA),
    body: SafeArea(
      top: top,
      child: _fitted(
        context,
        alignment,
        FittedBox(
          fit: BoxFit.contain,
          child: SizedBox(
            width: 390,
            height: 844,
            child: GestureDetector(
              onVerticalDragStart: widget.runtime == null ? null : (_) => _dragged = 0,
              onVerticalDragUpdate: widget.runtime == null ? null : (details) => _dragged += details.primaryDelta ?? 0,
              onVerticalDragEnd: widget.runtime == null
                  ? null
                  : (details) => widget.runtime!.swipe(
                      context,
                      screen.number,
                      _swipeSpeed(details.primaryVelocity ?? 0),
                    ),
              child: Stack(
                children: [
                  Positioned.fill(
                    child: widget.runtime == null
                        ? IgnorePointer(child: screen.builder())
                        : _DesignScope(
                            runtime: widget.runtime!,
                            slots: _slots,
                            child: ScreenFinish(
                              key: _design,
                              role: widget.role,
                              screen: screen.number,
                              touchable: [for (final x in actions) _shown(x)],
                              child: screen.builder(),
                            ),
                          ),
                  ),
                  for (final action in _quiet(actions))
                    Positioned.fromRect(
                      rect: _shown(action),
                      child: GestureDetector(
                        behavior: HitTestBehavior.opaque,
                        excludeFromSemantics: true,
                        onTap: () => widget.runtime!.unavailable(
                          context,
                          screen.number,
                          action,
                          _textsIn(_shown(action)),
                        ),
                      ),
                    ),
                  for (final action in actions)
                    Positioned.fromRect(
                      rect: _shown(action),
                      // The screen below is built first, so its slots are known here.
                      child: Builder(
                        builder: (_) => Semantics(
                          // Alone on its screen, it would otherwise grow to the whole screen.
                          container: true,
                          button: true,
                          label: _label(action),
                          child: _touch(context, action),
                        ),
                      ),
                    ),
                  ...?widget.runtime?.extras(context, screen.number),
                  if (reviewMode)
                    Positioned(
                      left: 12,
                      top: 4,
                      child: Semantics(
                        button: true,
                        label: 'فهرس المعاينة',
                        child: GestureDetector(
                          key: const ValueKey('review-index'),
                          onTap: () => _review(context),
                          child: Container(
                            padding: const EdgeInsets.symmetric(
                              horizontal: 10,
                              vertical: 5,
                            ),
                            decoration: BoxDecoration(
                              color: const Color(0xFF0B1B3B),
                              borderRadius: BorderRadius.circular(8),
                            ),
                            child: const Text(
                              'QA',
                              style: TextStyle(
                                color: Colors.white,
                                fontSize: 12,
                              ),
                            ),
                          ),
                        ),
                      ),
                    ),
                ],
              ),
            ),
          ),
        ),
      ),
    ),
  );
}

/// Screens whose top is dark, where the phone's clock has to be light.
const _darkTop = {'rider 1', 'control 1'};

/// A control that the design has no drawing for: its label on mint, or a round
/// button where there is no room for a label.
class _ShownAction extends StatelessWidget {
  const _ShownAction({required this.label, this.icon});
  final String label;
  final IconData? icon;

  @override
  Widget build(BuildContext context) => icon == null
      ? DecoratedBox(
          decoration: BoxDecoration(
            color: const Color(0xFFE6FAF7),
            borderRadius: BorderRadius.circular(14),
          ),
          child: Center(
            child: Padding(
              // Tajawal's letters stand above the middle of their line.
              padding: const EdgeInsets.only(top: 4),
              // The button around it already carries the name.
              child: Text(
                label,
                semanticsLabel: '',
                textAlign: TextAlign.center,
                style: const TextStyle(
                  fontFamily: 'Tajawal',
                  fontSize: 14,
                  fontWeight: FontWeight.bold,
                  color: Color(0xFF006F79),
                ),
              ),
            ),
          ),
        )
      : CustomPaint(painter: _RoundButton(icon!));
}

class _RoundButton extends CustomPainter {
  const _RoundButton(this.icon);
  final IconData icon;
  @override
  void paint(Canvas canvas, Size size) => paintRoundButton(
    canvas,
    size.center(Offset.zero),
    size.width / 2,
    icon,
    24,
  );
  @override
  bool shouldRepaint(_RoundButton old) => old.icon != icon;
}
