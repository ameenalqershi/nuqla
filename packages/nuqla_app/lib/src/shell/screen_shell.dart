import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../authentication/application/auth_controller.dart';
import '../shared/error_message.dart';
import 'screen_fields.dart';

/// What every feature needs from the running app: the session, the typed
/// values, navigation, notices, and one way to say that something changed.
final class ScreenShell {
  ScreenShell({required this.role, required this.auth, required VoidCallback redraw})
    : _redraw = redraw,
      _actor = auth.session?.actorId;

  final String role;
  final AuthController auth;
  final VoidCallback _redraw;
  final String? _actor;
  final _beforeRedraw = <VoidCallback>[];
  final _sessionListeners = <VoidCallback>[];
  final _watched = <ChangeNotifier>[];
  late final fields = ScreenFields(blocked: () => auth.busy || locked || _holds.any((busy) => busy()));
  final _holds = <bool Function()>[];

  /// True while a short command that has no controller of its own is running.
  bool locked = false;
  bool disposed = false;

  /// The screen stack of the app; null before the first screen is shown.
  NavigatorState? navigator;

  /// The open screens in their order.
  ScreenStack? stack;

  /// How often an open screen reads again; null when it does not.
  Duration? refreshEvery;

  /// Grows when another person signs in, so an older answer is dropped.
  int epoch = 0;

  /// Follows [controller] for as long as the app runs, then disposes it.
  T watch<T extends ChangeNotifier>(T controller) {
    controller.addListener(changed);
    _watched.add(controller);
    return controller;
  }

  /// No field accepts typing while [busy] is true.
  void holdFieldsWhile(bool Function() busy) => _holds.add(busy);

  /// Runs before every redraw that a state change causes.
  void beforeRedraw(VoidCallback check) => _beforeRedraw.add(check);

  void onSessionChange(VoidCallback listener) {
    _sessionListeners.add(listener);
    auth.addListener(listener);
  }

  /// Every feature is ready: from here on the session redraws the screens.
  void start() => auth.addListener(changed);

  void changed() {
    if (disposed) return;
    for (final check in _beforeRedraw) {
      check();
    }
    // The screens of another person are built from nothing, never redrawn.
    if (_actor != auth.session?.actorId) {
      epoch++;
      return;
    }
    redraw();
  }

  void redraw() {
    if (disposed) return;
    if (_held) {
      _missed = true;
    } else {
      _redraw();
    }
  }

  bool _held = false, _missed = false;

  /// Runs a [read] that nobody asked for without showing its steps: the screens
  /// are redrawn once, when all of it arrived.
  Future<void> quietly(Future<Object?> Function() read) async {
    _held = true;
    try {
      await background(read());
    } finally {
      showNow();
    }
  }

  /// Shows what a quiet read held back; whatever it still does is seen at once.
  void showNow() {
    if (!_held) return;
    _held = false;
    if (!_missed) return;
    _missed = false;
    redraw();
  }

  /// A field on the same navigator as [context] has the keyboard.
  static bool typing(BuildContext context) {
    final field = FocusManager.instance.primaryFocus?.context;
    return field != null &&
        field.mounted &&
        field.findAncestorWidgetOfExactType<EditableText>() != null &&
        identical(Navigator.maybeOf(field), Navigator.maybeOf(context));
  }

  TextEditingController field(String id) => fields.controller(id);
  String text(String id) => field(id).text.trim();

  Widget input(
    String key,
    Text original, {
    bool secret = false,
    TextInputType? keyboard,
    int? length,
    bool digits = false,
    String? hint,
    bool enabled = true,
    bool autofocus = false,
    ValueChanged<String>? onChanged,
    VoidCallback? onSearch,
    String? next,
    VoidCallback? onDone,
    List<String>? autofill,
  }) => fields.input(
    key,
    original,
    secret: secret,
    keyboard: keyboard,
    length: length,
    digits: digits,
    hint: hint,
    enabled: enabled,
    autofocus: autofocus,
    onChanged: onChanged,
    onSearch: onSearch,
    next: next,
    onDone: onDone,
    autofill: autofill,
  );

  /// The screen is in front and the same session is still usable.
  bool here(BuildContext context) =>
      context.mounted && !disposed && ModalRoute.of(context)?.isCurrent == true && !auth.busy;

  /// The screen still exists and the same person is signed in.
  bool live(BuildContext context, int since) => !disposed && context.mounted && since == epoch;

  Future<void>? _reading;

  /// Marks [read] as one that a timer started and nobody asked for, so a press
  /// made meanwhile waits for it instead of being refused as busy.
  Future<void> background(Future<Object?> read) {
    final Future<void> mine = read.then((_) {}, onError: (_) {});
    _reading = mine;
    return mine.whenComplete(() {
      if (identical(_reading, mine)) _reading = null;
    });
  }

  bool get reading => _reading != null;

  /// Ends with the background read, or after a while when the network is slow.
  Future<void> quiet() async => _reading?.timeout(const Duration(seconds: 5), onTimeout: showNow);

  /// Waits for a read that [work] has under way, so what a person does meanwhile
  /// is not lost. It gives up after a while instead of holding the screen.
  Future<void> whenIdle(Listenable work, bool Function() busy) async {
    if (!busy()) return;
    final idle = Completer<void>();
    void check() {
      if (!busy() && !idle.isCompleted) idle.complete();
    }

    work.addListener(check);
    try {
      await idle.future.timeout(const Duration(seconds: 20), onTimeout: () {});
    } finally {
      work.removeListener(check);
    }
  }

  /// The presses being answered now, the current one included.
  final _presses = <Object>{};

  /// A press that opened this page may wait until it closes; it must not hold it back.
  void arrived() => _presses.clear();

  /// Someone's press is being answered, or the session is changing.
  bool get busy => _presses.isNotEmpty || locked || auth.busy || auth.restoring;
  Future<bool> pressed(Future<bool> Function() answer) async {
    final press = Object();
    _presses.add(press);
    try {
      return await answer();
    } finally {
      _presses.remove(press);
    }
  }

  /// For a press that needs [work] while it is [busy]. What the screen loads by
  /// itself is waited for, so the press is not lost; work that another press
  /// started is not repeated. True when this press must do nothing.
  Future<bool> occupied(BuildContext context, Listenable work, bool Function() busy) async {
    if (!busy()) return false;
    if (_presses.length > 1) return true;
    final slow = Timer(const Duration(milliseconds: 600), () {
      if (here(context)) notice(context, 'جارٍ التحميل، لحظة من فضلك');
    });
    await whenIdle(work, busy);
    slow.cancel();
    if (!context.mounted || !here(context)) return true;
    ScaffoldMessenger.maybeOf(context)?.hideCurrentSnackBar();
    if (busy()) notice(context, 'الاتصال بطيء. أعد المحاولة بعد قليل.');
    return busy();
  }

  /// A drawn button that is none now was pressed: says [why], or else what the row itself [shown]s.
  void explain(BuildContext context, String? why, List<String> shown) {
    // An empty row of a list is not a button, and says nothing.
    if (shown.isEmpty || !here(context)) return;
    final (title, state) = (shown.first, shown.skip(1).join(' '));
    notice(context, why ?? (state.isNotEmpty ? '$title: $state' : _telling.hasMatch(title) ? title : '$title: غير متاح الآن'));
  }

  static final _telling = RegExp('^(جارٍ|تعذر|لا |لم )');

  /// Staff pressed something their role does not allow: the original control 50
  /// says so and shows the role. Always true, so a press can answer with it.
  bool denied(BuildContext context, String text) {
    if (!context.mounted || !here(context)) return true;
    denial = text;
    go(context, 50);
    return true;
  }

  /// What the original control 50 names.
  String? denial;

  /// What the original control 55 names; without a note it keeps the original one.
  ({String title, String? note})? done;

  void notice(BuildContext context, String text) {
    if (!context.mounted) return;
    // A save that lost to another person's has its own original page.
    if (role == 'control' && text == changedMeanwhile && here(context)) return go(context, 51);
    final messenger = ScaffoldMessenger.of(context);
    // The newest message matters most, so it never waits for an older one,
    // except for news that nobody had the time to read.
    if (_newsAt == null || DateTime.now().difference(_newsAt!) > const Duration(seconds: 1)) messenger.hideCurrentSnackBar();
    messenger.showSnackBar(NoticeBar(text: text));
  }

  DateTime? _newsAt;

  /// Says what somebody else did. It takes its turn after the page's own message.
  void news(BuildContext context, String text) {
    if (!context.mounted) return;
    _newsAt = DateTime.now();
    ScaffoldMessenger.of(context).showSnackBar(NoticeBar(text: text));
  }

  void go(BuildContext context, int screen, {bool replace = false}) {
    if (!context.mounted) return;
    FocusScope.of(context).unfocus();
    if (replace) {
      Navigator.of(context).pushReplacementNamed('/screen/$screen');
    } else {
      Navigator.of(context).pushNamed('/screen/$screen');
    }
  }

  /// Leaves every screen behind and starts again from [screen].
  void restart(BuildContext context, int screen) {
    if (context.mounted) Navigator.of(context).pushNamedAndRemoveUntil('/screen/$screen', (_) => false);
  }

  /// Goes back to [screen], or to the first one when it is not open.
  void backTo(BuildContext context, int screen) =>
      Navigator.of(context).popUntil((r) => r.isFirst || r.settings.name == '/screen/$screen');

  void dispose() {
    disposed = true;
    auth.removeListener(changed);
    for (final listener in _sessionListeners) {
      auth.removeListener(listener);
    }
    for (final controller in _watched.reversed) {
      controller
        ..removeListener(changed)
        ..dispose();
    }
    fields.dispose();
  }
}
