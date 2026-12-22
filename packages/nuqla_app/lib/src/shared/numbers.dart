/// The same text with Arabic and Persian digits written as 0 to 9.
String latinDigits(String text) => text.replaceAllMapped(
  RegExp('[\u0660-\u0669\u06F0-\u06F9]'),
  (m) => '${m[0]!.codeUnitAt(0) & 0xF}',
);

/// A typed number with up to [places] decimals as an integer, or null.
/// Arabic digits are accepted and nothing is rounded.
int? scaledNumber(String text, int places) {
  final plain = latinDigits(text.trim()).replaceAll('٫', '.');
  final match = RegExp('^([0-9]{1,9})(?:\\.([0-9]{1,$places}))?\$').firstMatch(plain);
  return match == null ? null : int.parse(match[1]! + (match[2] ?? '').padRight(places, '0'));
}

/// The reverse of [scaledNumber], without useless zeros.
String plainNumber(int value, int places) {
  final digits = value.toString().padLeft(places + 1, '0'), split = digits.length - places;
  final decimals = digits.substring(split).replaceFirst(RegExp(r'0+$'), '');
  return decimals.isEmpty ? digits.substring(0, split) : '${digits.substring(0, split)}.$decimals';
}
