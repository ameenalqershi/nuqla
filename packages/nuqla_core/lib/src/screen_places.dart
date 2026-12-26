import 'package:flutter/material.dart';

/// A control, or a block of rows, that the design drew over something else, and where it goes instead.
///
/// The drawn control and its touch area both follow [placed], so they can not part.
class ScreenPlace {
  const ScreenPlace(this.from, this.to, {this.icon, this.danger = false, this.drawn = true});
  final Rect from;
  final Rect to;

  /// Set when there is no room for the label: the control becomes a round button with this icon.
  final IconData? icon;

  /// Set when the control refuses or removes something.
  final bool danger;

  /// False for a second copy of a control that is already there.
  final bool drawn;

  bool holds(Rect rect) =>
      rect.left >= from.left - .5 &&
      rect.top >= from.top - .5 &&
      rect.right <= from.right + .5 &&
      rect.bottom <= from.bottom + .5;
  bool isFor(Rect rect) => holds(rect) && (rect.width - from.width).abs() < 1 && (rect.height - from.height).abs() < 1;

  /// True when the control is drawn anew rather than only moved.
  bool get redrawn => icon != null || danger || !drawn || from.size != to.size;
}

ScreenPlace? placeOf(String role, int screen, Rect rect) {
  for (final place in _places['$role $screen'] ?? const <ScreenPlace>[]) {
    if (place.holds(rect)) return place;
  }
  return null;
}

/// Where a rectangle of the exported screen is shown.
Rect placed(String role, int screen, Rect rect) {
  final place = placeOf(role, screen, rect);
  if (place == null) return rect;
  return place.isFor(rect) ? place.to : rect.shift(place.to.topLeft - place.from.topLeft);
}

// The line that says what a list covers stands closer to its title, and leaves room for the path of the screens.
// It ends where the title does, beside the button that goes back.
const _scope = ScreenPlace(Rect.fromLTWH(20, 90, 350, 16), Rect.fromLTWH(-28, 85, 350, 16));
const _reportScope = ScreenPlace(Rect.fromLTWH(20, 91, 350, 16), Rect.fromLTWH(-28, 85, 350, 16));

const _places = <String, List<ScreenPlace>>{
  // Two labels covered the wordmark.
  'rider 2': [
    ScreenPlace(Rect.fromLTWH(80, 56, 100, 40), Rect.fromLTWH(78, 52, 48, 48), icon: Icons.notifications_none_rounded),
    ScreenPlace(Rect.fromLTWH(185, 56, 110, 40), Rect.fromLTWH(136, 52, 48, 48), icon: Icons.my_location_rounded),
  ],
  // The button stood on the edge of the header.
  'rider 8': [ScreenPlace(Rect.fromLTWH(20, 177, 130, 40), Rect.fromLTWH(20, 167, 130, 40))],
  // Both buttons touched the card above them.
  'rider 9': [
    ScreenPlace(Rect.fromLTWH(20, 675, 165, 40), Rect.fromLTWH(20, 690, 165, 40)),
    ScreenPlace(Rect.fromLTWH(195, 675, 175, 40), Rect.fromLTWH(195, 690, 175, 40)),
  ],
  // A sliver between two buttons, too low for a finger.
  'rider 36': [
    ScreenPlace(Rect.fromLTWH(20, 730, 350, 18), Rect.fromLTWH(34, 69, 44, 44), icon: Icons.refresh_rounded),
  ],
  // The reason covered the time left to answer.
  'captain 2': [ScreenPlace(Rect.fromLTWH(20, 625, 130, 40), Rect.fromLTWH(20, 346, 130, 40))],
  // The button covered the call to the rider.
  'captain 4': [ScreenPlace(Rect.fromLTWH(20, 680, 155, 40), Rect.fromLTWH(20, 555, 155, 40))],
  // Two buttons covered the title of the row.
  'captain 8': [ScreenPlace(Rect.fromLTWH(20, 686, 350, 65), Rect.fromLTWH(20, 732, 350, 65))],
  // The filter covered "all trips".
  'control 3': [ScreenPlace(Rect.fromLTWH(20, 83, 92, 40), Rect.fromLTWH(20, 48, 92, 40)), _scope],
  'control 5': [_scope],
  // A small loose button for the other answer to the same question.
  'control 8': [ScreenPlace(Rect.fromLTWH(20, 680, 160, 40), Rect.fromLTWH(20, 692, 350, 48), danger: true)],
  // Three buttons were pressed between the title and the first row, where the path of the screens is too.
  'control 26': [
    ScreenPlace(Rect.fromLTWH(20, 83, 305, 30), Rect.fromLTWH(20, 103, 305, 30)),
    ScreenPlace(Rect.fromLTWH(20, 114, 350, 676), Rect.fromLTWH(20, 137, 350, 676)),
  ],
  // The same button twice, one under the other.
  'control 27': [ScreenPlace(Rect.fromLTWH(20, 700, 165, 40), Rect.fromLTWH(20, 636, 350, 65), drawn: false), _scope],
  'control 29': [_scope],
  'control 45': [_reportScope],
  'control 46': [_reportScope],
};
