import 'dart:typed_data';
import 'package:flutter/material.dart';
import 'package:printing/printing.dart';
import 'package:share_plus/share_plus.dart';

/// Opens the phone's own sheet, where the person saves the file or sends it.
Future<bool> shareFile(String name, String contentType, Uint8List bytes) async {
  try {
    final result = await SharePlus.instance.share(ShareParams(
      files: [XFile.fromData(bytes, mimeType: contentType, name: name)], fileNameOverrides: [name]));
    return result.status != ShareResultStatus.unavailable;
  } on Exception {
    return false;
  }
}

/// The pages of a PDF report, drawn by the phone's own PDF reader.
Widget pdfPages(Uint8List bytes) => PdfPreview(
  build: (_) => bytes,
  useActions: false,
  dynamicLayout: false,
  loadingWidget: const CircularProgressIndicator(),
  scrollViewDecoration: const BoxDecoration(color: Color(0xFFF4F8FA)),
  onError: (_, _) => const Center(child: Text('تعذر عرض الصفحات هنا. احفظ الملف ثم افتحه.')),
);
