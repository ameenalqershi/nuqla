import 'package:flutter/material.dart';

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
    this.reviewMode = const bool.fromEnvironment(
      'NUQLA_REVIEW_MODE',
      defaultValue: false,
    ),
  });
  final String role;
  final Map<int, ScreenSpec> screens;
  final int start;
  final int? initialScreen;
  final bool reviewMode;

  @override
  Widget build(BuildContext context) => MaterialApp(
    title: 'NUQLA $role',
    debugShowCheckedModeBanner: false,
    theme: ThemeData(
      fontFamily: 'Tajawal',
      colorScheme: ColorScheme.fromSeed(seedColor: const Color(0xFF00B59E)),
    ),
    builder: (_, child) =>
        Directionality(textDirection: TextDirection.rtl, child: child!),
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
      ),
      transitionsBuilder: (_, animation, _, child) =>
          FadeTransition(opacity: animation, child: child),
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
  });
  final ScreenSpec screen;
  final Map<int, ScreenSpec> screens;
  final String role;
  final int start;
  final bool reviewMode;

  @override
  State<_ScreenView> createState() => _ScreenViewState();
}

class _ScreenViewState extends State<_ScreenView> {
  ScreenSpec get screen => widget.screen;
  Map<int, ScreenSpec> get screens => widget.screens;
  int get start => widget.start;
  bool get reviewMode => widget.reviewMode;
  final Map<String, String> _selected = {};
  void _activate(BuildContext context, ScreenAction action) {
    if (action.selection != null) {
      setState(() => _selected[action.selection!] = action.id);
      return;
    }
    if (action.notice != null) {
      ScaffoldMessenger.of(
        context,
      ).showSnackBar(SnackBar(content: Text(action.notice!)));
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
  Widget build(BuildContext context) => Scaffold(
    key: ValueKey('screen-${screen.number}'),
    backgroundColor: const Color(0xFFF4F8FA),
    body: SafeArea(
      child: Center(
        child: FittedBox(
          fit: BoxFit.contain,
          child: SizedBox(
            width: 390,
            height: 844,
            child: Stack(
              children: [
                Positioned.fill(child: IgnorePointer(child: screen.builder())),
                for (final action in screen.actions)
                  Positioned.fromRect(
                    rect: action.rect,
                    child: Semantics(
                      button: true,
                      label: action.label,
                      child: GestureDetector(
                        key: ValueKey(action.id),
                        behavior: HitTestBehavior.opaque,
                        onTap: () => _activate(context, action),
                        child: action.visible
                            ? DecoratedBox(
                                decoration: BoxDecoration(
                                  color: const Color(0xFFE6FAF7),
                                  borderRadius: BorderRadius.circular(14),
                                ),
                                child: Center(
                                  child: Text(
                                    action.label,
                                    textAlign: TextAlign.center,
                                    style: const TextStyle(
                                      fontFamily: 'Tajawal',
                                      fontSize: 14,
                                      fontWeight: FontWeight.bold,
                                      color: Color(0xFF006F79),
                                    ),
                                  ),
                                ),
                              )
                            : DecoratedBox(
                                decoration: BoxDecoration(
                                  borderRadius: BorderRadius.circular(14),
                                  border:
                                      _selected[action.selection] == action.id
                                      ? Border.all(
                                          color: const Color(0xFF00B59E),
                                          width: 2,
                                        )
                                      : null,
                                ),
                                child: const SizedBox.expand(),
                              ),
                      ),
                    ),
                  ),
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
                            style: TextStyle(color: Colors.white, fontSize: 12),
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
  );
}
