import 'dart:typed_data';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/copy_text.dart';
import '../captain_text.dart';
import '../document_review_controller.dart';

/// The files of one captain, one after another, each beside what the account
/// says, so the reviewer compares without going back and forth.
class DocumentViewer extends StatefulWidget {
  const DocumentViewer(this.review, this.documents, {super.key, this.first = 0, this.captain, required this.kinds});

  final DocumentReviewController review;
  final List<Document> documents;
  final int first;
  final Captain? captain;
  final Map<String, String> kinds;

  @override
  State<DocumentViewer> createState() => _DocumentViewerState();
}

class _DocumentViewerState extends State<DocumentViewer> {
  Glass get _glass => Glass.of(context);
  late int _index = widget.first;
  late Future<Uint8List?> _file = _read();

  Document get _document => widget.documents[_index];

  Future<Uint8List?> _read() async {
    // The dialog is on the screen before the review says that it is busy.
    await null;
    return widget.review.open(_document);
  }

  void _show(int index) => setState(() {
    _index = index;
    _file = _read();
  });

  /// What to compare the file with.
  List<(String, String)> get _facts {
    final d = _document, c = widget.captain, v = c?.vehicle, number = widget.review.nationalNumber;
    return [
      if (c != null) ('الكابتن', captainName(c)),
      if (d.kind.contains('vehicle') && v != null) ...[
        ('المركبة', '${v.make} ${v.model} ${v.manufactureYear} • ${v.color}'),
        ('رقم اللوحة', v.plate),
      ] else if (number != null)
        ('الرقم الوطني', number),
      ('الحالة', documentState(d)),
      if (d.reuploadInstructions?.isNotEmpty == true) ('المطلوب من الكابتن', d.reuploadInstructions!),
    ];
  }

  @override
  Widget build(BuildContext context) => FutureBuilder(
    key: ValueKey(_document.id),
    future: _file,
    builder: (context, file) {
      final loading = file.connectionState != ConnectionState.done, many = widget.documents.length > 1;
      return Directionality(
        textDirection: TextDirection.rtl,
        child: GlassBackdrop(
          child: Scaffold(
            backgroundColor: Colors.transparent,
            appBar: AppBar(
              automaticallyImplyLeading: false,
              title: Text(widget.kinds[_document.kind] ?? _document.kind),
              actions: [
                if (many)
                  Center(
                    child: Text(
                      '${_index + 1} من ${widget.documents.length}',
                      style: _glass.words(13.5, color: _glass.quiet),
                    ),
                  ),
                const SizedBox(width: 16),
              ],
            ),
            body: Column(
              children: [
                Expanded(
                  child: Center(
                    child: loading
                        ? const Column(
                            mainAxisSize: MainAxisSize.min,
                            children: [CircularProgressIndicator(), SizedBox(height: 16), Text('جارٍ فتح الوثيقة')],
                          )
                        : file.data == null
                        ? _failed()
                        : _image(file.data!),
                  ),
                ),
                _details(loading: loading),
              ],
            ),
          ),
        ),
      );
    },
  );

  Widget _image(Uint8List bytes) => InteractiveViewer(
    key: const ValueKey('document-file-viewer'),
    maxScale: 6,
    child: Padding(
      padding: const EdgeInsets.all(12),
      child: Image.memory(
        bytes,
        fit: BoxFit.contain,
        width: double.infinity,
        filterQuality: FilterQuality.medium,
        semanticLabel: widget.kinds[_document.kind],
        errorBuilder: (_, _, _) => const Text('تعذر عرض الصورة'),
      ),
    ),
  );

  Widget _failed() => Padding(
    padding: const EdgeInsets.all(24),
    child: Column(
      mainAxisSize: MainAxisSize.min,
      children: [
        Icon(Icons.broken_image_outlined, size: 48, color: _glass.accent),
        const SizedBox(height: 12),
        Text(
          _document.file == null ? 'لا يوجد ملف محفوظ لهذه الوثيقة' : widget.review.error ?? 'الملف غير متاح',
          textAlign: TextAlign.center,
        ),
        if (_document.file != null) ...[
          const SizedBox(height: 16),
          FilledButton(onPressed: () => _show(_index), child: const Text('إعادة المحاولة')),
        ],
      ],
    ),
  );

  Widget _details({required bool loading}) => Material(
    color: _glass.solid,
    shape: RoundedRectangleBorder(
      borderRadius: const BorderRadius.vertical(top: Radius.circular(30)),
      side: BorderSide(color: _glass.edge),
    ),
    child: SafeArea(
      top: false,
      child: Padding(
        padding: const EdgeInsets.fromLTRB(20, 16, 20, 12),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            for (final (name, value) in _facts)
              Padding(
                padding: const EdgeInsets.only(bottom: 10),
                child: Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    SizedBox(
                      width: 116,
                      child: Text(name, style: _glass.words(13.5, color: _glass.quiet)),
                    ),
                    Expanded(child: Text(value, style: _glass.words(14, strong: true))),
                    if (name == 'الرقم الوطني')
                      InkWell(
                        onTap: () => copyText(value),
                        child: Icon(
                          Icons.copy_outlined,
                          size: 20,
                          color: _glass.accent,
                          semanticLabel: 'نسخ الرقم الوطني',
                        ),
                      ),
                  ],
                ),
              ),
            const SizedBox(height: 4),
            Row(
              children: [
                if (widget.documents.length > 1) ...[
                  Expanded(
                    child: OutlinedButton(
                      onPressed: loading || _index == 0 ? null : () => _show(_index - 1),
                      child: const Text('السابقة'),
                    ),
                  ),
                  const SizedBox(width: 8),
                  Expanded(
                    child: OutlinedButton(
                      onPressed: loading || _index == widget.documents.length - 1 ? null : () => _show(_index + 1),
                      child: const Text('التالية'),
                    ),
                  ),
                  const SizedBox(width: 8),
                ],
                Expanded(
                  child: FilledButton(onPressed: () => Navigator.pop(context), child: const Text('إغلاق')),
                ),
              ],
            ),
          ],
        ),
      ),
    ),
  );
}
