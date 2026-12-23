import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shell/screen_shell.dart';
import '../settlement_desk.dart';

/// Reads one settlement before its screen opens. False means it is ready, so
/// the original target may open.
Future<bool> openSettlement(ScreenShell shell, SettlementDesk desk, BuildContext c, Settlement row) async {
  if (await shell.occupied(c, desk, () => desk.busy)) return true;
  final done = await desk.open(row);
  if (!c.mounted || !shell.here(c)) return true;
  if (!done) {
    shell.notice(c, desk.error ?? 'تعذر فتح التسوية');
    return true;
  }
  return false;
}
