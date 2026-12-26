import 'package:flutter/material.dart';

/// The look of one app: a soft coloured backdrop, clear glass over it and one accent.
///
/// The rider's is light, for the street by day; the captain's and the control room's are dark, for long hours.
@immutable
final class Glass extends ThemeExtension<Glass> {
  const Glass({
    required this.dark,
    required this.backdrop,
    required this.blobs,
    required this.ink,
    required this.accent,
    required this.onAccent,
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

  final bool dark;

  /// The page behind everything, and the three lights in it.
  final Color backdrop;
  final List<Color> blobs;

  final Color ink, accent, onAccent;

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
    backdrop: Color(0xFFDDE8E8),
    blobs: [Color(0x8564CBC2), Color(0x6BF6B488), Color(0x758FB7DE)],
    ink: Color(0xFF0C2230),
    accent: Color(0xFF006B69),
    onAccent: Color(0xFFFCFFFF),
    fill: Color(0xFFFDFEFF),
    strength: .56,
    edge: Color(0xD1FCFEFF),
    cast: Color(0x3B0B3A44),
    solid: Color(0xFFF2F7F7),
    ok: Color(0xFF1F7A4A),
    warn: Color(0xFF9A5600),
    bad: Color(0xFFB3261E),
    map: MapInk.day,
  );

  static const captain = Glass(
    dark: true,
    backdrop: Color(0xFF08191F),
    blobs: [Color(0x8C147A82), Color(0x38FFA83C), Color(0x99124260)],
    ink: Color(0xFFE8F3F3),
    accent: Color(0xFFFFB84D),
    onAccent: Color(0xFF2A1900),
    fill: Color(0xFFD6F4F6),
    strength: .085,
    edge: Color(0x2BE2FAFC),
    cast: Color(0x73000000),
    solid: Color(0xFF11272E),
    ok: Color(0xFF74CE96),
    warn: Color(0xFFFFBE64),
    bad: Color(0xFFFF8880),
    map: MapInk(
      land: Color(0xFF0E2027),
      road: Color(0xFF274049),
      roadEdge: Color(0xFF152A32),
      main: Color(0xFF3A555D),
      mainEdge: Color(0xFF1B333B),
      water: Color(0xFF0B3444),
      green: Color(0xFF15352F),
      name: Color(0xFF9FB9BF),
      mainName: Color(0xFFD9C7A2),
      halo: Color(0xFF0E2027),
      route: Color(0xFFFFB84D),
      routeEdge: Color(0xFF2A1900),
      person: Color(0xFFFFB84D),
    ),
  );

  static const control = Glass(
    dark: true,
    backdrop: Color(0xFF13111F),
    blobs: [Color(0x805A45A8), Color(0x3D4FC9A8), Color(0x8C2B3A86)],
    ink: Color(0xFFF0EEF8),
    accent: Color(0xFF86E3CA),
    onAccent: Color(0xFF06261E),
    fill: Color(0xFFE8E4FA),
    strength: .08,
    edge: Color(0x29F0ECFF),
    cast: Color(0x73000000),
    solid: Color(0xFF1F1C30),
    ok: Color(0xFF74CE96),
    warn: Color(0xFFFFBE64),
    bad: Color(0xFFFF8880),
    map: MapInk(
      land: Color(0xFF191728),
      road: Color(0xFF34314C),
      roadEdge: Color(0xFF211F33),
      main: Color(0xFF4A4668),
      mainEdge: Color(0xFF28253C),
      water: Color(0xFF17304A),
      green: Color(0xFF1E3536),
      name: Color(0xFFAEA9C8),
      mainName: Color(0xFFD5CFEA),
      halo: Color(0xFF191728),
      route: Color(0xFF86E3CA),
      routeEdge: Color(0xFF06261E),
      person: Color(0xFF86E3CA),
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
  Color get well => dark ? ink.withValues(alpha: .08) : const Color(0x12064A58);
  Color get tint => dark ? accent.withValues(alpha: .15) : const Color(0xFF00A79B).withValues(alpha: .17);
  Color get alarm => bad.withValues(alpha: dark ? .16 : .11);
  static const star = Color(0xFFE79A1F);

  /// The light falls on glass from its upper corner.
  LinearGradient sheen([double more = 1]) => LinearGradient(
    begin: const Alignment(.55, -1),
    end: const Alignment(-.55, 1),
    colors: [
      fill.withValues(alpha: (strength * 1.35 * more).clamp(0, 1)),
      fill.withValues(alpha: (strength * .78 * more).clamp(0, 1)),
    ],
  );

  /// The accent where the light falls on it.
  Color bright(double night, double day) =>
      dark ? Color.lerp(accent, Colors.white, night)! : Color.lerp(accent, const Color(0xFF0FA79B), day)!;

  LinearGradient get glow =>
      LinearGradient(begin: Alignment.topCenter, end: Alignment.bottomCenter, colors: [bright(.16, .40), accent]);

  /// A bar of a chart; the best day stands out.
  LinearGradient bar({required bool best}) => LinearGradient(
    begin: Alignment.topCenter,
    end: Alignment.bottomCenter,
    colors: [
      accent.withValues(alpha: best ? 1 : .46),
      accent.withValues(alpha: best ? .62 : .20),
    ],
  );

  LinearGradient get hero => LinearGradient(
    begin: Alignment.topRight,
    end: Alignment.bottomLeft,
    colors: [bright(.20, .42), accent],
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
    0xFFA7E5DD => accent.withValues(alpha: .34),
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
    0x3300B59E => accent.withValues(alpha: .20),
    0x44FF7A6B => bad.withValues(alpha: .27),
    0x550B1B3B => Color(dark ? 0x99000000 : 0x660B1B2B),
    _ => drawn,
  };

  /// The same on a surface in the accent colour.
  Color lit(Color drawn) => switch (drawn.toARGB32()) {
    0xFFE6FAF7 || 0xFFF4F8FA => onAccent.withValues(alpha: .18),
    0x3300B59E => onAccent.withValues(alpha: .08),
    0xFFFFFFFF || 0xFF006F79 || 0xFF00B59E || 0xFF0B1B3B => onAccent,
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
  });
  final Color land, road, roadEdge, main, mainEdge, water, green, name, mainName, halo, route, routeEdge, person;

  static const day = MapInk(
    land: Color(0xFFEAF0EE),
    road: Color(0xFFFEFFFF),
    roadEdge: Color(0xFFD3DEDD),
    main: Color(0xFFFFF1D2),
    mainEdge: Color(0xFFE6D3A2),
    water: Color(0xFFB5DBE6),
    green: Color(0xFFCBE3D0),
    name: Color(0xFF556B77),
    mainName: Color(0xFF6B5A24),
    halo: Color(0xFFFEFFFF),
    route: Color(0xFF00807B),
    routeEdge: Color(0xFFFEFFFF),
    person: Color(0xFF006B69),
  );
}
