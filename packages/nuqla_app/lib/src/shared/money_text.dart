import 'package:nuqla_api_client/nuqla_api_client.dart';

/// An amount as the app shows it: rials with two decimals.
String moneyText(Money amount) {
  if (amount.currency != 'YER') return '—';
  final units = amount.minorUnits;
  final sign = units < 0 ? '-' : '';
  final absolute = units.abs();
  return '$sign${absolute ~/ 100}.${(absolute % 100).toString().padLeft(2, '0')} ر.ي';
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
