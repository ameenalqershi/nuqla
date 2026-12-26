import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';

/// The server needs a category and color that the original form does not show.
class VehicleDetailsSheet extends StatefulWidget {
  const VehicleDetailsSheet(this.categories, this.previous, {super.key});
  final List<VehicleCategory> categories;
  final Vehicle? previous;
  @override
  State<VehicleDetailsSheet> createState() => _SheetState();
}

class _SheetState extends State<VehicleDetailsSheet> {
  late final _color = TextEditingController(text: widget.previous?.color);
  late VehicleCategory? _category =
      widget.categories.where((c) => c.id == widget.previous?.categoryId).firstOrNull ??
      (widget.categories.length == 1 ? widget.categories.single : null);
  @override
  void dispose() {
    _color.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Directionality(
    textDirection: TextDirection.rtl,
    child: SafeArea(
      child: SingleChildScrollView(
        padding: EdgeInsets.fromLTRB(20, 4, 20, 20 + MediaQuery.viewInsetsOf(context).bottom),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            for (final c in widget.categories)
              ListTile(
                key: ValueKey('vehicle-category-${c.id}'),
                leading: Icon(c == _category ? Icons.radio_button_checked : Icons.radio_button_off),
                title: Text(c.name),
                subtitle: Text('عدد المقاعد: ${c.seats}'),
                onTap: () => setState(() => _category = c),
              ),
            const SizedBox(height: 10),
            TextField(
              key: const ValueKey('vehicle-color'),
              controller: _color,
              maxLength: 64,
              decoration: const InputDecoration(labelText: 'لون المركبة'),
              onChanged: (_) => setState(() {}),
            ),
            FilledButton(
              key: const ValueKey('vehicle-details-save'),
              style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52)),
              onPressed: _category == null || _color.text.trim().isEmpty
                  ? null
                  : () => Navigator.pop(context, (_category!, _color.text.trim())),
              child: const Text('حفظ المركبة'),
            ),
          ],
        ),
      ),
    ),
  );
}
