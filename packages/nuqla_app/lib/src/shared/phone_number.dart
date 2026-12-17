/// Keeps the plus sign before the number inside Arabic text.
String phoneText(String phone) => '\u2066$phone\u2069';

/// A Yemeni mobile number in its full form, or null.
String? yemenPhone(String typed) {
  var digits = typed.replaceAll(RegExp(r'[\s-]'), '');
  if (RegExp(r'^7[0-9]{8}$').hasMatch(digits)) digits = '+967$digits';
  return RegExp(r'^\+9677[0-9]{8}$').hasMatch(digits) ? digits : null;
}
