import 'package:nuqla_api_client/nuqla_api_client.dart';

/// An amount as the app shows it: rials with thousands separated, and the
/// fils only when there are any (1,250 ر.ي and 1,250.50 ر.ي).
String moneyText(Money amount) {
  if (amount.currency != 'YER') return '—';
  final units = amount.minorUnits;
  final sign = units < 0 ? '-' : '';
  final absolute = units.abs(), fils = absolute % 100;
  return '$sign${groupedDigits(absolute ~/ 100)}${fils == 0 ? '' : '.${fils.toString().padLeft(2, '0')}'} ر.ي';
}

/// A whole number with its thousands separated by commas.
String groupedDigits(int value) {
  final digits = value.abs().toString(), out = StringBuffer(value < 0 ? '-' : '');
  for (var i = 0; i < digits.length; i++) {
    if (i > 0 && (digits.length - i) % 3 == 0) out.write(',');
    out.write(digits[i]);
  }
  return out.toString();
}

/// A change in hundredths of a percent, with its sign.
String changeText(int basisPoints) {
  final value = basisPoints / 100;
  return '${value > 0 ? '+' : ''}${value.toStringAsFixed(2)}%';
}

/// Amounts are typed in whole rials, in Arabic or Latin digits.
Money? readRials(String typed) {
  final digits = typed
      .replaceAllMapped(RegExp('[٠-٩]'), (m) => '${m[0]!.codeUnitAt(0) - 0x660}')
      .replaceAll(RegExp(r'[,٬\s]'), '');
  final rials = RegExp(r'^[0-9]{1,9}$').hasMatch(digits) ? int.parse(digits) : 0;
  return rials > 0 ? Money(minorUnits: rials * 100, currency: 'YER') : null;
}

bool validMoney(Money? m) => m == null || m.currency == 'YER' && m.minorUnits >= 0;
