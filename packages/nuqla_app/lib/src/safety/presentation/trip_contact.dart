import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shared/phone_number.dart';
import '../../shell/screen_shell.dart';
import '../safety_desk.dart';

/// Calls the other side of a running trip. The number is asked for each time
/// and never kept.
final class TripContact {
  TripContact(this.shell, this.desk, {required this.trip, this.dial});

  final ScreenShell shell;
  final SafetyDesk desk;
  final Trip? Function() trip;
  final Future<bool> Function(String)? dial;
  static const _running = {'assigned', 'arriving', 'arrived', 'inProgress'};

  Trip? get running => _running.contains(trip()?.status) ? trip() : null;

  Future<void> call(BuildContext c, String party) async {
    final trip = running;
    if (trip == null) {
      shell.notice(c, 'الاتصال متاح أثناء الرحلة فقط');
      return;
    }
    if (desk.busy) return;
    final phone = await desk.contact(trip, party);
    if (!shell.here(c)) return;
    if (phone == null) {
      shell.notice(c, desk.error ?? 'تعذر الاتصال الآن');
      return;
    }
    if (dial != null && await dial!(phone)) return;
    if (shell.here(c)) shell.notice(c, 'تعذر فتح الاتصال. اطلب الرقم ${phoneText(phone)}');
  }
}
