import 'package:flutter/material.dart';

/// The icon of a subject, the same on every list that names it.
const subjectIcons = {
  'trip': Icons.directions_car_outlined,
  'payment': Icons.account_balance_wallet_outlined,
  'settlement': Icons.receipt_long_outlined,
  'account': Icons.person_outline,
  'support': Icons.support_agent_outlined,
  'safety': Icons.shield_outlined,
  'broadcast': Icons.campaign_outlined,
  'setting': Icons.tune,
  'other': Icons.help_outline,
};

/// The number at the end of a row's key.
int rowOf(String key) => int.tryParse(key.split('-').last) ?? -1;
