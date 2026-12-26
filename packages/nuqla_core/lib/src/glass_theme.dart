import 'package:flutter/material.dart';

import 'glass.dart';

/// What the screens do not draw themselves: messages, questions, choices and calendars, in the same look.
ThemeData glassTheme(Glass glass) {
  final scheme = ColorScheme.fromSeed(
    seedColor: glass.accent,
    brightness: glass.dark ? Brightness.dark : Brightness.light,
    primary: glass.accent,
    onPrimary: glass.onAccent,
    surface: glass.solid,
    onSurface: glass.ink,
    onSurfaceVariant: glass.quiet,
    error: glass.bad,
    outline: glass.ink.withValues(alpha: .28),
    outlineVariant: glass.line,
    surfaceTint: Colors.transparent,
  );
  RoundedRectangleBorder corners(double radius) => RoundedRectangleBorder(
    borderRadius: BorderRadius.circular(radius),
    side: BorderSide(color: glass.edge),
  );
  return ThemeData(
    useMaterial3: true,
    fontFamily: Glass.text,
    fontFamilyFallback: Glass.signs,
    colorScheme: scheme,
    scaffoldBackgroundColor: glass.backdrop,
    extensions: [glass],
    splashFactory: InkRipple.splashFactory,
    iconTheme: IconThemeData(color: glass.ink),
    dividerTheme: DividerThemeData(color: glass.line, thickness: 1, space: 1),
    progressIndicatorTheme: ProgressIndicatorThemeData(color: glass.accent, linearTrackColor: glass.well),
    textSelectionTheme: TextSelectionThemeData(
      cursorColor: glass.accent,
      selectionColor: glass.accent.withValues(alpha: .28),
      selectionHandleColor: glass.accent,
    ),
    snackBarTheme: SnackBarThemeData(
      behavior: SnackBarBehavior.floating,
      // Above the main button that most screens keep at the bottom.
      insetPadding: const EdgeInsets.fromLTRB(16, 5, 16, 100),
      backgroundColor: glass.dark ? Color.lerp(glass.solid, glass.ink, .10) : const Color(0xFF14303B),
      contentTextStyle: glass.words(14, color: glass.dark ? glass.ink : const Color(0xFFF4FAFA)),
      actionTextColor: glass.dark ? glass.accent : const Color(0xFF8FE3D6),
      elevation: 8,
      shape: glass.dark ? corners(18) : RoundedRectangleBorder(borderRadius: BorderRadius.circular(18)),
    ),
    dialogTheme: DialogThemeData(
      backgroundColor: glass.solid,
      elevation: 12,
      barrierColor: Color(glass.dark ? 0xA6000000 : 0x6B0B1B2B),
      titleTextStyle: glass.title(18),
      contentTextStyle: glass.words(14.5, color: glass.quiet),
      shape: corners(28),
    ),
    datePickerTheme: DatePickerThemeData(
      backgroundColor: glass.solid,
      headerForegroundColor: glass.ink,
      shape: corners(28),
      headerHeadlineStyle: glass.title(24),
      dayShape: WidgetStatePropertyAll(RoundedRectangleBorder(borderRadius: BorderRadius.circular(13))),
    ),
    timePickerTheme: TimePickerThemeData(backgroundColor: glass.solid, shape: corners(28)),
    popupMenuTheme: PopupMenuThemeData(color: glass.solid, shape: corners(18), textStyle: glass.words(14)),
    bottomSheetTheme: BottomSheetThemeData(
      backgroundColor: glass.solid,
      modalBackgroundColor: glass.solid,
      modalBarrierColor: Color(glass.dark ? 0xA6000000 : 0x6B0B1B2B),
      showDragHandle: true,
      dragHandleColor: glass.ink.withValues(alpha: .22),
      dragHandleSize: const Size(40, 4),
      clipBehavior: Clip.antiAlias,
      shape: RoundedRectangleBorder(
        borderRadius: const BorderRadius.vertical(top: Radius.circular(30)),
        side: BorderSide(color: glass.edge),
      ),
    ),
    listTileTheme: ListTileThemeData(
      iconColor: glass.accent,
      textColor: glass.ink,
      titleTextStyle: glass.words(15, strong: true),
      subtitleTextStyle: glass.words(12.5, color: glass.quiet),
    ),
    appBarTheme: AppBarTheme(
      backgroundColor: Colors.transparent,
      foregroundColor: glass.ink,
      elevation: 0,
      scrolledUnderElevation: 0,
      titleTextStyle: glass.title(19),
    ),
    filledButtonTheme: FilledButtonThemeData(
      style: FilledButton.styleFrom(
        backgroundColor: glass.accent,
        foregroundColor: glass.onAccent,
        textStyle: glass.title(15),
        minimumSize: const Size(72, 48),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(15)),
      ),
    ),
    outlinedButtonTheme: OutlinedButtonThemeData(
      style: OutlinedButton.styleFrom(
        foregroundColor: glass.ink,
        textStyle: glass.words(14.5, strong: true),
        side: BorderSide(color: glass.ink.withValues(alpha: .20)),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(15)),
      ),
    ),
    textButtonTheme: TextButtonThemeData(
      style: TextButton.styleFrom(
        foregroundColor: glass.accent,
        textStyle: glass.words(14.5, strong: true),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(13)),
      ),
    ),
    chipTheme: ChipThemeData(
      backgroundColor: glass.well,
      selectedColor: glass.accent,
      side: BorderSide(color: glass.line),
      labelStyle: glass.words(13, strong: true),
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(20)),
    ),
    // Fields in sheets and questions. Those on the screens say themselves that they have no border.
    inputDecorationTheme: InputDecorationTheme(
      filled: true,
      fillColor: glass.well,
      border: OutlineInputBorder(borderRadius: BorderRadius.circular(15)),
      hintStyle: glass.words(14, color: glass.quiet),
      labelStyle: glass.words(14, color: glass.quiet),
      errorStyle: glass.words(12, color: glass.bad),
    ),
  );
}
