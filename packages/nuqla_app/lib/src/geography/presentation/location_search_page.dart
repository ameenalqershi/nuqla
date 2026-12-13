import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../application/location_search_controller.dart';

class LocationSearchPage extends StatefulWidget {
  const LocationSearchPage({super.key, required this.api, this.title = 'البحث عن مكان'});
  final NuqlaClient api;
  final String title;
  @override
  State<LocationSearchPage> createState() => _LocationSearchPageState();
}

class _LocationSearchPageState extends State<LocationSearchPage> {
  late final controller = LocationSearchController(widget.api);
  final query = TextEditingController();
  @override
  void dispose() { controller.dispose(); query.dispose(); super.dispose(); }
  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text(widget.title)),
    body: SafeArea(child: ListenableBuilder(listenable: controller, builder: (_, _) => Column(children: [
      Padding(padding: const EdgeInsets.all(16), child: TextField(
        key: const ValueKey('location-query'), controller: query, autofocus: true,
        textInputAction: TextInputAction.search, maxLength: 200,
        decoration: InputDecoration(labelText: 'اسم الحي أو الشارع أو المعلم',
          suffixIcon: IconButton(tooltip: 'بحث', onPressed: () => controller.search(query.text), icon: const Icon(Icons.search))),
        onSubmitted: controller.search,
      )),
      if (controller.busy) const LinearProgressIndicator(),
      if (controller.error != null) Padding(padding: const EdgeInsets.all(16), child: Column(children: [
        Text(controller.error!, semanticsLabel: controller.error),
        TextButton(onPressed: () => controller.search(query.text), child: const Text('إعادة المحاولة')),
      ])),
      if (!controller.busy && controller.searched && controller.items.isEmpty && controller.error == null)
        const Padding(padding: EdgeInsets.all(24), child: Text('لم نعثر على نتائج. جرّب اسمًا آخر داخل اليمن.')),
      Expanded(child: ListView.separated(
        itemCount: controller.items.length + (controller.nextCursor == null ? 0 : 1),
        separatorBuilder: (_, _) => const Divider(height: 1),
        itemBuilder: (_, index) {
          if (index == controller.items.length) return TextButton(
            onPressed: controller.busy ? null : () => controller.search(query.text, more: true), child: const Text('المزيد'));
          final address = controller.items[index];
          return ListTile(leading: const Icon(Icons.location_on_outlined), title: Text(address.label),
            subtitle: Text(address.formattedAddress), onTap: () => Navigator.pop(context, address));
        },
      )),
      const Padding(padding: EdgeInsets.all(12), child: Text('Google Maps', style: TextStyle(fontSize: 12))),
    ]))),
  );
}
