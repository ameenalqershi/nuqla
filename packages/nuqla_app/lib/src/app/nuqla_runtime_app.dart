import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import '../authentication/presentation/login_page.dart';
import 'app_dependencies.dart';

class NuqlaRuntimeApp extends StatefulWidget {
  const NuqlaRuntimeApp({super.key, required this.role, required this.homeBuilder, this.dependencies});
  final String role;
  final Widget Function(AppDependencies dependencies) homeBuilder;
  final AppDependencies? dependencies;
  @override
  State<NuqlaRuntimeApp> createState() => _NuqlaRuntimeAppState();
}
class _NuqlaRuntimeAppState extends State<NuqlaRuntimeApp> {
  late final AppDependencies dependencies;
  @override
  void initState() { super.initState(); dependencies = widget.dependencies ?? AppDependencies(role: widget.role); dependencies.auth.restore(); }
  @override
  void dispose() { if (widget.dependencies == null) dependencies.dispose(); super.dispose(); }
  @override
  Widget build(BuildContext context) => ListenableBuilder(listenable: dependencies.auth, builder: (_, _) => MaterialApp(
    key: ValueKey(dependencies.auth.session?.actorId ?? 'signed-out'),
    title: 'نُقلة', debugShowCheckedModeBanner: false, locale: const Locale('ar'),
    supportedLocales: const [Locale('ar'), Locale('en')], localizationsDelegates: GlobalMaterialLocalizations.delegates,
    theme: ThemeData(useMaterial3: true, fontFamily: 'Tajawal', scaffoldBackgroundColor: const Color(0xFFF4F8FA),
      colorScheme: ColorScheme.fromSeed(seedColor: const Color(0xFF006F79)),
      inputDecorationTheme: const InputDecorationTheme(border: OutlineInputBorder(), filled: true, fillColor: Colors.white),
      filledButtonTheme: FilledButtonThemeData(style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52)))),
    home: ListenableBuilder(listenable: dependencies.auth, builder: (_, _) {
      final auth = dependencies.auth;
      if (auth.restoring) return const Scaffold(body: Center(child: CircularProgressIndicator()));
      if (auth.session == null) return LoginPage(controller: auth, role: widget.role);
      return KeyedSubtree(key: ValueKey(auth.session!.actorId), child: widget.homeBuilder(dependencies));
    }),
  ));
}
