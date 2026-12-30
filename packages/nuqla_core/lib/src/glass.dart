import 'package:flutter/material.dart';

/// The look of one app, taken from the mark of فائد: black, white and one orange dot.
///
/// The three apps share the colours in different shares. The rider's is light with black buttons, for the street
/// by day; the captain's is black with orange buttons, for the night; the control room's is graphite with white
/// buttons, for long hours. Whatever is alive in any of them is orange: a place, a route, what is chosen.
@immutable
final class Glass extends ThemeExtension<Glass> {
  const Glass({
    required this.dark,
    required this.backdrop,
    required this.blobs,
    required this.ink,
    required this.accent,
    required this.onAccent,
    required this.main,
    required this.mainLit,
    required this.onMain,
    required this.onHero,
    required this.fill,
    required this.strength,
    required this.edge,
    required this.cast,
    required this.solid,
    required this.ok,
    required this.warn,
    required this.bad,
    required this.map,
  });

  /// The dot of the mark.
  static const dot = Color(0xFFFF6A04);

  final bool dark;

  /// The page behind everything, and the three lights in it.
  final Color backdrop;
  final List<Color> blobs;

  /// Letters, and the orange that letters and icons can have on the grounds of this app.
  final Color ink, accent, onAccent;

  /// The main button and the card with the one number of a screen: its colour, where the light falls on it, and
  /// what is written there.
  final Color main, mainLit, onMain;

  /// The disc on that card, the dot of the mark seen from close by.
  final Color onHero;

  /// The colour of the glass, and how much of it there is.
  final Color fill;
  final double strength;
  final Color edge, cast;

  /// What stands over a map or a scrolling page, where clear glass could not be read.
  final Color solid;
  final Color ok, warn, bad;
  final MapInk map;

  static const rider = Glass(
    dark: false,
    backdrop: Color(0xFFF0F0F2),
    blobs: [Color(0x2EFF8A3D), Color(0x3DD5D7DC), Color(0x5CFFFFFF)],
    ink: Color(0xFF0B0B0C),
    accent: Color(0xFFB94300),
    onAccent: Color(0xFFFFFFFF),
    main: Color(0xFF0B0B0C),
    mainLit: Color(0xFF333338),
    onMain: Color(0xFFFFFFFF),
    onHero: dot,
    fill: Color(0xFFFFFFFF),
    strength: .62,
    edge: Color(0xD9FFFFFF),
    cast: Color(0x2B17171C),
    solid: Color(0xFFFAFAFA),
    ok: Color(0xFF1F7A4A),
    warn: Color(0xFF8A5A00),
    bad: Color(0xFFBF1D2C),
    map: MapInk(
      land: Color(0xFFF0F0F1),
      road: Color(0xFFFFFFFF),
      roadEdge: Color(0xFFDCDCDF),
      main: Color(0xFFFFE6D2),
      mainEdge: Color(0xFFEBC9AE),
      water: Color(0xFFC9DAE6),
      green: Color(0xFFD9E5D6),
      name: Color(0xFF5E5E66),
      mainName: Color(0xFF7A4A26),
      halo: Color(0xFFFFFFFF),
      route: dot,
      routeEdge: Color(0xFFFFFFFF),
      person: dot,
      end: Color(0xFF0B0B0C),
    ),
  );

  static const captain = Glass(
    dark: true,
    backdrop: Color(0xFF070708),
    blobs: [Color(0x21FF6A04), Color(0x3326262B), Color(0x5C2E2E34)],
    ink: Color(0xFFF7F7F8),
    accent: Color(0xFFFF7D22),
    onAccent: Color(0xFF0B0B0C),
    main: dot,
    mainLit: Color(0xFFFF9145),
    onMain: Color(0xFF0B0B0C),
    onHero: Color(0xFF0B0B0C),
    fill: Color(0xFFFFFFFF),
    strength: .075,
    edge: Color(0x26FFFFFF),
    cast: Color(0x80000000),
    solid: Color(0xFF161618),
    ok: Color(0xFF74CE96),
    warn: Color(0xFFFFD36B),
    bad: Color(0xFFFF7F86),
    map: MapInk(
      land: Color(0xFF131315),
      road: Color(0xFF2B2B2F),
      roadEdge: Color(0xFF1B1B1E),
      main: Color(0xFF414147),
      mainEdge: Color(0xFF222226),
      water: Color(0xFF172530),
      green: Color(0xFF19241C),
      name: Color(0xFFA6A6AE),
      mainName: Color(0xFFD9C4B4),
      halo: Color(0xFF131315),
      route: dot,
      routeEdge: Color(0xFF070708),
      person: dot,
      end: Color(0xFFF7F7F8),
    ),
  );

  static const control = Glass(
    dark: true,
    backdrop: Color(0xFF17181B),
    blobs: [Color(0x705B606C), Color(0x40454A55), Color(0x80363A44)],
    ink: Color(0xFFF7F7F8),
    accent: Color(0xFFFF8A3A),
    onAccent: Color(0xFF0B0B0C),
    main: Color(0xFFECECEE),
    mainLit: Color(0xFFFFFFFF),
    onMain: Color(0xFF0B0B0C),
    onHero: dot,
    fill: Color(0xFFFFFFFF),
    strength: .075,
    edge: Color(0x24FFFFFF),
    cast: Color(0x73000000),
    solid: Color(0xFF232428),
    ok: Color(0xFF74CE96),
    warn: Color(0xFFFFD36B),
    bad: Color(0xFFFF8A90),
    map: MapInk(
      land: Color(0xFF1D1E22),
      road: Color(0xFF37393F),
      roadEdge: Color(0xFF26272C),
      main: Color(0xFF4D5058),
      mainEdge: Color(0xFF2C2D33),
      water: Color(0xFF1D2F3D),
      green: Color(0xFF223027),
      name: Color(0xFFB2B4BC),
      mainName: Color(0xFFDDCBBE),
      halo: Color(0xFF1D1E22),
      route: dot,
      routeEdge: Color(0xFF0B0B0C),
      person: dot,
      end: Color(0xFFF7F7F8),
    ),
  );

  static Glass forRole(String role) => switch (role) {
    'captain' => captain,
    'control' => control,
    _ => rider,
  };

  static Glass of(BuildContext context) => Theme.of(context).extension<Glass>() ?? rider;

  /// Titles, amounts and buttons.
  static const display = 'packages/nuqla_core/Alexandria';

  /// Everything that is read.
  static const text = 'packages/nuqla_core/NuqlaText';

  /// The signs neither font has.
  static const signs = ['NuqlaSymbols', 'Tajawal'];

  Color get quiet => ink.withValues(alpha: dark ? .70 : .72);
  Color get faint => ink.withValues(alpha: .46);
  Color get line => ink.withValues(alpha: .10);
  Color get well => ink.withValues(alpha: dark ? .08 : .055);
  Color get tint => dark ? ink.withValues(alpha: .10) : dot.withValues(alpha: .13);
  Color get alarm => bad.withValues(alpha: dark ? .16 : .11);
  static const star = dot;

  /// The light falls on glass from its upper corner.
  LinearGradient sheen([double more = 1]) => LinearGradient(
    begin: const Alignment(.55, -1),
    end: const Alignment(-.55, 1),
    colors: [
      fill.withValues(alpha: (strength * 1.35 * more).clamp(0, 1)),
      fill.withValues(alpha: (strength * .78 * more).clamp(0, 1)),
    ],
  );

  LinearGradient get glow =>
      LinearGradient(begin: Alignment.topCenter, end: Alignment.bottomCenter, colors: [mainLit, main]);

  /// A bar of a chart; the best day stands out.
  LinearGradient bar({required bool best}) => LinearGradient(
    begin: Alignment.topCenter,
    end: Alignment.bottomCenter,
    colors: [
      best ? dot : ink.withValues(alpha: dark ? .30 : .20),
      best ? dot.withValues(alpha: .72) : ink.withValues(alpha: dark ? .10 : .07),
    ],
  );

  LinearGradient get hero => LinearGradient(
    begin: Alignment.topRight,
    end: Alignment.bottomLeft,
    colors: [mainLit, main],
    stops: const [0, .7],
  );

  /// A line of text in the fonts of the app.
  TextStyle words(double size, {bool strong = false, Color? color}) => TextStyle(
    fontFamily: text,
    fontFamilyFallback: signs,
    fontSize: size,
    fontWeight: strong ? FontWeight.w600 : FontWeight.w500,
    height: 1.35,
    leadingDistribution: TextLeadingDistribution.even,
    color: color ?? ink,
  );

  /// A title, an amount or the words of a button.
  TextStyle title(double size, {Color? color, FontWeight weight = FontWeight.w600}) => TextStyle(
    fontFamily: display,
    fontFamilyFallback: signs,
    fontSize: size,
    fontWeight: weight,
    height: 1.35,
    leadingDistribution: TextLeadingDistribution.even,
    color: color ?? ink,
  );

  /// The colour that stands here for a colour of the drawn screens. Colours of its own pass unchanged.
  Color dressed(Color drawn) => switch (drawn.toARGB32()) {
    0xFF0B1B3B || 0xFF071A38 => ink,
    0xFF607586 || 0xFF768896 => quiet,
    0xFF006F79 || 0xFF00B59E || 0xFF005D65 || 0xFF005A6A || 0xFF00A995 => accent,
    0xFFE6FAF7 => tint,
    0xFFA7E5DD => dot.withValues(alpha: .34),
    0xFFFFFFFF => fill.withValues(alpha: dark ? strength * 1.6 : .8),
    0xFFF4F8FA => well,
    0xFFC5D4D9 || 0xFFB8C7D1 => ink.withValues(alpha: .22),
    0xFFE0E9ED => line,
    0xFFFFEAE5 || 0xFFFFE4DF => alarm,
    0xFFFF7A6B || 0xFFA8443D || 0xFFB8423A || 0xFFB8463E => bad,
    0xFFF6F2E8 || 0xFFF5F1E9 => map.land,
    0xFFE8EDF0 || 0xFFE5EDF0 || 0xFFCDD9DF => map.road,
    0xFFD5E1E7 || 0xFFD4E0E5 => map.roadEdge,
    0xFFCFDFD5 => map.green,
    0xFFE09A1A => warn,
    0xFFD64545 => bad,
    0xFF9AAAB5 => faint,
    0x3300B59E => dot.withValues(alpha: .22),
    0x44FF7A6B => dot.withValues(alpha: .27),
    0x550B1B3B => Color(dark ? 0x99000000 : 0x66000000),
    _ => drawn,
  };

  /// The colour of a drawn shape, where [dressed] is for letters: a shape may have the pure orange of the mark.
  Color shaped(Color drawn) => switch (drawn.toARGB32()) {
    0xFF006F79 || 0xFF00B59E || 0xFF00A995 => dot,
    _ => dressed(drawn),
  };

  /// The same on the main button and on the card with the one number.
  Color lit(Color drawn) => switch (drawn.toARGB32()) {
    0xFFE6FAF7 || 0xFFF4F8FA => onMain.withValues(alpha: .18),
    0x3300B59E => onMain.withValues(alpha: .08),
    0xFFFFFFFF || 0xFF006F79 || 0xFF00B59E || 0xFF0B1B3B => onMain,
    _ => dressed(drawn),
  };

  @override
  Glass copyWith() => this;

  @override
  Glass lerp(Glass? other, double t) => t < .5 ? this : other ?? this;
}

/// The colours of a drawn street map.
@immutable
final class MapInk {
  const MapInk({
    required this.land,
    required this.road,
    required this.roadEdge,
    required this.main,
    required this.mainEdge,
    required this.water,
    required this.green,
    required this.name,
    required this.mainName,
    required this.halo,
    required this.route,
    required this.routeEdge,
    required this.person,
    required this.end,
  });
  final Color land, road, roadEdge, main, mainEdge, water, green, name, mainName, halo, route, routeEdge;

  /// Where a trip begins and where someone stands, and where it ends.
  final Color person, end;
}
