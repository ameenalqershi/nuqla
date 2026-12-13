import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../data/profile_repository.dart';
import '../application/profile_controller.dart';

class ProfilePage extends StatefulWidget {
  const ProfilePage({super.key, required this.api});
  final NuqlaClient api;
  @override
  State<ProfilePage> createState() => _ProfilePageState();
}
class _ProfilePageState extends State<ProfilePage> {
  late final ProfileController controller;
  final form = GlobalKey<FormState>();
  final name = TextEditingController(), email = TextEditingController(), phone = TextEditingController();
  @override
  void initState() { super.initState(); controller = ProfileController(ProfileRepository(widget.api)); _reload(); }
  Future<void> _reload() async {
    if (await controller.load() && mounted) { final p = controller.profile!; name.text = p.fullName; email.text = p.email ?? ''; phone.text = p.emergencyPhone ?? ''; }
  }
  @override
  void dispose() { controller.dispose(); name.dispose(); email.dispose(); phone.dispose(); super.dispose(); }
  @override
  Widget build(BuildContext context) => Scaffold(appBar: AppBar(title: const Text('حسابي'), actions: [IconButton(onPressed: controller.busy ? null : _reload, icon: const Icon(Icons.refresh), tooltip: 'تحديث')]),
    body: ListenableBuilder(listenable: controller, builder: (context, _) {
      if (controller.profile == null && controller.busy) return const Center(child: CircularProgressIndicator());
      return Center(child: ConstrainedBox(constraints: const BoxConstraints(maxWidth: 560), child: ListView(padding: const EdgeInsets.all(24), children: [
        if (controller.error != null) ...[Text(controller.error!, style: TextStyle(color: Theme.of(context).colorScheme.error)), TextButton(onPressed: _reload, child: const Text('إعادة المحاولة'))],
        if (controller.profile != null) Form(key: form, child: Column(children: [
          ListTile(leading: const Icon(Icons.phone), title: Text(controller.profile!.phone, textDirection: TextDirection.ltr)),
          TextFormField(key: const ValueKey('profile-name'), controller: name, enabled: !controller.busy, decoration: const InputDecoration(labelText: 'الاسم الكامل'), validator: (v) => (v?.trim().length ?? 0) >= 2 ? null : 'أدخل الاسم الكامل'),
          const SizedBox(height: 16),
          TextFormField(controller: email, enabled: !controller.busy, keyboardType: TextInputType.emailAddress, decoration: const InputDecoration(labelText: 'البريد الإلكتروني (اختياري)')),
          const SizedBox(height: 16),
          TextFormField(controller: phone, enabled: !controller.busy, keyboardType: TextInputType.phone, decoration: const InputDecoration(labelText: 'رقم الطوارئ (اختياري)', hintText: '+967')),
          const SizedBox(height: 24),
          FilledButton(onPressed: controller.busy ? null : () async {
            if (!form.currentState!.validate()) return;
            final saved = await controller.save(name.text.trim(), email.text.trim().isEmpty ? null : email.text.trim(), phone.text.trim().isEmpty ? null : phone.text.trim());
            if (saved && context.mounted) ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text('تم حفظ البيانات')));
          }, child: Text(controller.busy ? 'جارٍ الحفظ…' : 'حفظ التغييرات')),
        ])),
      ])));
    }));
}
