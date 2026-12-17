import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../network/request_key.dart';
import 'private_files.dart';

/// One private image on its way to the server. A retry continues where the last
/// attempt stopped and never uploads the same image twice.
final class DocumentUpload {
  DocumentUpload(this.image, this.purpose);
  final PickedImage image;
  final String purpose;
  String? _id, _completeKey;
  bool _stored = false;
  // Support files go through the ticket operations, which riders may also use.
  bool get _support => purpose == 'ticket';

  /// The verified file ID, or null when the session changed meanwhile.
  Future<String?> send(NuqlaClient api, PrivateFileTransfer files, Duration interval, bool Function() current) async {
    if (_id == null) {
      final body = FileUploadRequest(
            fileName: image.contentType == 'image/png' ? 'document.png' : 'document.jpg',
            contentType: image.contentType,
            sizeBytes: image.bytes.length,
            sha256: image.digest,
            purpose: purpose,
          ),
          key = newRequestKey();
      final ticket = await (_support
          ? api.createAttachmentUpload(idempotencyKey: key, body: body)
          : api.createDocumentUpload(idempotencyKey: key, body: body));
      if (!current()) return null;
      await files.upload(ticket, image);
      if (!current()) return null;
      _id = ticket.uploadId;
    }
    final id = _id!;
    if (!_stored) {
      final key = _completeKey ??= newRequestKey();
      var state = await (_support
          ? api.completeAttachmentUpload(id: id, idempotencyKey: key)
          : api.completeDocumentUpload(id: id, idempotencyKey: key));
      for (var i = 0; i < 45 && state.status == 'verifying' && current(); i++) {
        await Future<void>.delayed(interval);
        if (current())
          state = await (_support ? api.getAttachmentUploadState(id: id) : api.getDocumentUploadState(id: id));
      }
      if (!current()) return null;
      if (state.uploadId != id) throw const FormatException('Invalid upload state');
      if (state.status == 'verifying') throw const FormatException('ما زال فحص الملف جاريًا، أعد المحاولة بعد قليل');
      if (state.status != 'ready') throw const RefusedFile();
      _stored = true;
    }
    return id;
  }
}

/// The scan refused this image; another one is needed.
final class RefusedFile extends FormatException {
  const RefusedFile() : super('لم يُقبل الملف بعد فحصه، اختر صورة أخرى');
}
