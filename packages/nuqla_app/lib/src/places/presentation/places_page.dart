import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../application/places_controller.dart';
import '../data/api_places_repository.dart';
import 'place_editor_page.dart';

class PlacesPage extends StatefulWidget {
  const PlacesPage({super.key, required this.api, this.select = false});
  final NuqlaClient api;
  final bool select;
  @override
  State<PlacesPage> createState() => _PlacesPageState();
}

class _PlacesPageState extends State<PlacesPage> {
  late final controller = PlacesController(ApiPlacesRepository(widget.api));
  @override
  void initState() { super.initState(); controller.load(); }
  @override
  void dispose() { controller.dispose(); super.dispose(); }
  void edit([SavedPlace? place]) => Navigator.push<void>(context,
    MaterialPageRoute(builder: (_) => PlaceEditorPage(api: widget.api, controller: controller, previous: place)));
  Future<void> remove(SavedPlace place) async {
    final confirmed = await showDialog<bool>(context: context, builder: (context) => AlertDialog(
      title: const Text('حذف المكان؟'), content: Text(place.label), actions: [
        TextButton(onPressed: () => Navigator.pop(context, false), child: const Text('إلغاء')),
        TextButton(onPressed: () => Navigator.pop(context, true), child: const Text('حذف')),
      ],
    ));
    if (mounted && confirmed == true) await controller.delete(place);
  }
  @override
  Widget build(BuildContext context) => ListenableBuilder(listenable: controller, builder: (_, _) => Scaffold(
    appBar: AppBar(title: const Text('الأماكن المحفوظة'), actions: [IconButton(tooltip: 'تحديث', onPressed: controller.busy ? null : controller.load, icon: const Icon(Icons.refresh))]),
    floatingActionButton: FloatingActionButton.extended(onPressed: controller.busy ? null : () => edit(), icon: const Icon(Icons.add), label: const Text('إضافة مكان')),
    body: RefreshIndicator(onRefresh: controller.load, child: ListView(padding: const EdgeInsets.fromLTRB(16, 16, 16, 100), children: [
      if (controller.busy) const LinearProgressIndicator(),
      if (controller.error != null) Card(child: Padding(padding: const EdgeInsets.all(16), child: Column(children: [
        Text(controller.error!), TextButton(onPressed: controller.busy ? null : controller.load, child: const Text('إعادة المحاولة')),
      ]))),
      if (!controller.busy && controller.items.isEmpty && controller.error == null)
        const Padding(padding: EdgeInsets.symmetric(vertical: 64), child: Column(children: [
          Icon(Icons.bookmark_border, size: 56), SizedBox(height: 16), Text('احفظ أماكنك لتصل إليها بسرعة'),
        ])),
      for (final place in controller.items) Card(child: ListTile(
        leading: Icon(place.kind == 'home' ? Icons.home_outlined : place.kind == 'work' ? Icons.work_outline : Icons.place_outlined),
        title: Text(place.label), subtitle: Text(place.address.formattedAddress),
        onTap: controller.busy ? null : () => widget.select ? Navigator.pop(context, place.address) : edit(place),
        trailing: PopupMenuButton<String>(enabled: !controller.busy,
          onSelected: (value) => value == 'delete' ? remove(place) : edit(place),
          itemBuilder: (_) => const [PopupMenuItem(value: 'edit', child: Text('تعديل')), PopupMenuItem(value: 'delete', child: Text('حذف'))]),
      )),
      if (controller.nextCursor != null) TextButton(onPressed: controller.busy ? null : () => controller.load(more: true), child: const Text('المزيد')),
    ])),
  ));
}
