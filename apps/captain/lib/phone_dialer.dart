import 'package:url_launcher/url_launcher.dart';

/// Opens the dialler; the person still presses call.
Future<bool> dialPhone(String phone) async {
  try {
    return await launchUrl(Uri(scheme: 'tel', path: phone));
  } on Exception {
    return false;
  }
}

/// Opens WhatsApp, messages or the map outside this app.
Future<bool> openLink(Uri link) async {
  try {
    return await launchUrl(link, mode: LaunchMode.externalApplication);
  } on Exception {
    return false;
  }
}
