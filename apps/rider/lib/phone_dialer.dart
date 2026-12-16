import 'package:url_launcher/url_launcher.dart';

/// Opens the dialler; the person still presses call.
Future<bool> dialPhone(String phone) async {
  try {
    return await launchUrl(Uri(scheme: 'tel', path: phone));
  } on Exception {
    return false;
  }
}
