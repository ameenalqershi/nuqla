import 'package:flutter/material.dart';
import 'package:nuqla_app/nuqla_app.dart';

class HomePage extends StatelessWidget {
  const HomePage({super.key, required this.dependencies});
  final AppDependencies dependencies;
  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('نُقلة — العميل'), actions: [
      IconButton(onPressed: dependencies.auth.busy ? null : dependencies.auth.logout, icon: const Icon(Icons.logout), tooltip: 'تسجيل الخروج'),
    ]),
    body: ListView(padding: const EdgeInsets.all(24), children: [
      const Text('أهلًا بك في نُقلة', style: TextStyle(fontSize: 28, fontWeight: FontWeight.bold)),
      const SizedBox(height: 24),
      Card(child: ListTile(leading: const Icon(Icons.bookmark_border), title: const Text('الأماكن المحفوظة'),
        subtitle: const Text('المنزل والعمل ووجهاتك المفضلة'), trailing: const Icon(Icons.chevron_left),
        onTap: () => Navigator.of(context).push(MaterialPageRoute<void>(builder: (_) => PlacesPage(api: dependencies.api))))),
      Card(child: ListTile(leading: const Icon(Icons.person_outline), title: const Text('حسابي'), subtitle: const Text('تعديل بياناتك ومعلومات الطوارئ'), trailing: const Icon(Icons.chevron_left),
        onTap: () => Navigator.of(context).push(MaterialPageRoute<void>(builder: (_) => ProfilePage(api: dependencies.api))))),
    ]),
  );
}
