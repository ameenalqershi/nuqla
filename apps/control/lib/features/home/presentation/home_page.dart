import 'package:flutter/material.dart';
import 'package:nuqla_app/nuqla_app.dart';

class HomePage extends StatelessWidget {
  const HomePage({super.key, required this.dependencies});
  final AppDependencies dependencies;
  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('نُقلة — الإدارة'), actions: [
      IconButton(onPressed: dependencies.auth.busy ? null : dependencies.auth.logout, icon: const Icon(Icons.logout), tooltip: 'تسجيل الخروج'),
    ]),
    body: ListView(padding: const EdgeInsets.all(24), children: [
      const Text('أهلًا بك في نُقلة', style: TextStyle(fontSize: 28, fontWeight: FontWeight.bold)),
      const SizedBox(height: 24),
    ]),
  );
}
