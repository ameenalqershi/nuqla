import 'package:flutter/material.dart';

import 'glass.dart';

/// The colours of the drawn cars: orange for the green one, graphite for the red and the blue ones, silver stays.
enum CarColours {
  silver(null, 0),
  orange(ColorFilter.matrix(_toOrange), 0),
  red(null, .55),
  blue(null, .85);

  const CarColours(this._filter, this._grey);
  final ColorFilter? _filter;

  /// How light the grey of a coloured car is on a light map.
  final double _grey;

  /// The car whose body is drawn in [body].
  static CarColours? of(Color? body) => switch (body?.toARGB32()) {
    0xFF005D65 => orange,
    0xFFB8463E => red,
    0xFF102D4A => blue,
    _ => null,
  };

  /// Turns the shine of the body, which is drawn as a gradient.
  ColorFilter? shine(Glass glass) {
    if (this == silver || this == orange) return _filter;
    final k = glass.dark ? _grey * 1.7 : _grey, r = .299 * k, g = .587 * k, b = .114 * k;
    return ColorFilter.matrix([r, g, b, 0, 0, r, g, b, 0, 0, r, g, b, 0, 4, 0, 0, 0, 1, 0]);
  }

  /// The colour of a part that is drawn in one colour.
  Color part(Color drawn, Glass glass) => switch (drawn.toARGB32()) {
    0xFF005D65 => const Color(0xFFB84700),
    0xFF00B59E => Glass.dot,
    0xFFB8463E || 0xFF102D4A => glass.dark ? const Color(0xFF606067) : const Color(0xFF2C2C30),
    0xFFFF7A6B || 0xFF255A82 => glass.dark ? const Color(0xFF8E8E96) : const Color(0xFF4A4A50),
    // The windows, the wheels and the lights.
    0xFF1D3442 => const Color(0xFF26262A),
    0xFF182630 => const Color(0xFF121214),
    0xFF233D50 || 0xFF243B4D => const Color(0xFF28292D),
    0xFF294658 => const Color(0xFF3B3C42),
    0xFFAFC8D8 => const Color(0xFFCFD2D8),
    _ => drawn,
  };

  static const _toOrange = <double>[
    -1.1507, -.9249, 2.6727, 0, 0, //
    .1541, -.1429, .8342, 0, 0,
    .9779, .1132, -.1042, 0, 0,
    0, 0, 0, 1, 0,
  ];
}
