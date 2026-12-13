import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../geography/presentation/location_search_page.dart';
import '../application/places_controller.dart';

class PlaceEditorPage extends StatefulWidget {
  const PlaceEditorPage({super.key, required this.api, required this.controller, this.previous});
  final NuqlaClient api;
  final PlacesController controller;
  final SavedPlace? previous;
  @override
  State<PlaceEditorPage> createState() => _PlaceEditorPageState();
}

class _PlaceEditorPageState extends State<PlaceEditorPage> {
  final form = GlobalKey<FormState>();
  late final label = TextEditingController(text: widget.previous?.label);
  late String kind = widget.previous?.kind ?? 'other';
  late Address? address = widget.previous?.address;
  @override
  void dispose() { label.dispose(); super.dispose(); }
  Future<void> choose() async {
    final selected = await Navigator.push<Address>(context, MaterialPageRoute(builder: (_) => LocationSearchPage(api: widget.api)));
    if (mounted && selected != null) setState(() => address = selected);
  }
  Future<void> save() async {
    if (!form.currentState!.validate() || address == null) return;
    final success = await widget.controller.save(SavePlace(label: label.text.trim(), kind: kind, address: address!), previous: widget.previous);
    if (mounted && success) Navigator.pop(context);
  }
  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text(widget.previous == null ? 'إضافة مكان' : 'تعديل المكان')),
    body: ListenableBuilder(listenable: widget.controller, builder: (_, _) => Form(key: form, child: ListView(
      padding: const EdgeInsets.all(24), children: [
        TextFormField(key: const ValueKey('place-label'), controller: label, maxLength: 100,
          decoration: const InputDecoration(labelText: 'اسم المكان'),
          validator: (value) => value == null || value.trim().isEmpty ? 'أدخل اسم المكان' : null),
        const SizedBox(height: 16),
        DropdownButtonFormField<String>(initialValue: kind, decoration: const InputDecoration(labelText: 'نوع المكان'),
          items: const [DropdownMenuItem(value: 'home', child: Text('المنزل')), DropdownMenuItem(value: 'work', child: Text('العمل')), DropdownMenuItem(value: 'other', child: Text('مكان آخر'))],
          onChanged: widget.controller.busy ? null : (value) => setState(() => kind = value!)),
        const SizedBox(height: 16),
        Card(child: ListTile(leading: const Icon(Icons.place_outlined),
          title: Text(address?.label ?? 'اختر الموقع'), subtitle: address == null ? null : Text(address!.formattedAddress),
          trailing: const Icon(Icons.chevron_left), onTap: widget.controller.busy ? null : choose)),
        const SizedBox(height: 16),
        if (widget.controller.error != null) Padding(padding: const EdgeInsets.only(bottom: 16), child: Text(widget.controller.error!)),
        FilledButton(key: const ValueKey('place-save'), onPressed: widget.controller.busy || address == null ? null : save,
          child: Text(widget.controller.busy ? 'جارٍ الحفظ…' : 'حفظ المكان')),
      ],
    ))),
  );
}
