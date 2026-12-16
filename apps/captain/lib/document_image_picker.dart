import 'dart:typed_data';
import 'package:image_picker/image_picker.dart';

/// System camera or photo picker. Only the photo the captain chooses is read.
Future<Uint8List?> pickDocumentImage({required bool camera}) async {
  final file = await ImagePicker().pickImage(
    source: camera ? ImageSource.camera : ImageSource.gallery,
    maxWidth: 2400,
    maxHeight: 2400,
    imageQuality: 88,
    // Location metadata is not needed to check a document.
    requestFullMetadata: false,
  );
  return file?.readAsBytes();
}
