import 'numbers.dart';

/// Keeps the plus sign before the number inside Arabic text.
String phoneText(String phone) => '\u2066$phone\u2069';

/// A Yemeni mobile number in its full form, or null. Arabic digits and the
/// usual ways of writing the country code are accepted.
String? yemenPhone(String typed) {
  var digits = latinDigits(typed).replaceAll(RegExp(r'[\s-]'), '').replaceFirst(RegExp(r'^(00967|967)(?=7)'), '+967');
  if (RegExp(r'^7[0-9]{8}$').hasMatch(digits)) digits = '+967$digits';
  return RegExp(r'^\+9677[0-9]{8}$').hasMatch(digits) ? digits : null;
}
