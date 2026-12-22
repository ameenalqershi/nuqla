import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shell/screen_shell.dart';
import '../safety_desk.dart';

/// Announces a new report over any control screen until someone answers it.
final class SafetyAlertBanner {
  SafetyAlertBanner(this.shell, this._safety) {
    _safety
      ..onAlert = _show
      ..addListener(_answered);
  }

  final ScreenShell shell;
  final SafetyDesk _safety;
  String? _shown;

  /// Opening the announced report any other way answers the message too.
  void _answered() {
    if (_shown == null || _safety.incident?.id != _shown) return;
    _shown = null;
    final navigator = shell.navigator;
    if (navigator != null && navigator.mounted) ScaffoldMessenger.of(navigator.context).clearMaterialBanners();
  }

  void _show(Incident incident) {
    final navigator = shell.navigator;
    if (navigator == null || !navigator.mounted) return;
    final messenger = ScaffoldMessenger.of(navigator.context);
    HapticFeedback.vibrate();
    _shown = incident.id;
    messenger
      ..clearMaterialBanners()
      ..showMaterialBanner(
        MaterialBanner(
          content: Text('${incidentCategories[incident.category] ?? 'بلاغ جديد'} • ${incident.referenceNumber}'),
          leading: const Icon(Icons.warning_amber_rounded),
          actions: [
            TextButton(onPressed: messenger.clearMaterialBanners, child: const Text('لاحقًا')),
            TextButton(
              key: const ValueKey('safety-alert-open'),
              child: const Text('فتح البلاغ'),
              onPressed: () async {
                messenger.clearMaterialBanners();
                if (await _safety.open(incident.id) && navigator.mounted) {
                  navigator.pushNamed('/screen/21');
                } else {
                  messenger.showSnackBar(NoticeBar(text: _safety.error ?? 'تعذر فتح البلاغ'));
                }
              },
            ),
          ],
        ),
      );
  }
}
