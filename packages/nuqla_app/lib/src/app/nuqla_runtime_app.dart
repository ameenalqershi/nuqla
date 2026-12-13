import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import 'app_dependencies.dart';
import 'original_design_runtime.dart';

/// Normal execution uses the same generated Figma screens as design review.
class NuqlaRuntimeApp extends StatefulWidget {
  const NuqlaRuntimeApp({
    super.key,
    required this.role,
    required this.screens,
    required this.start,
    required this.home,
    this.dependencies,
  });
  final String role;
  final Map<int, ScreenSpec> screens;
  final int start;
  final int home;
  final AppDependencies? dependencies;
  @override
  State<NuqlaRuntimeApp> createState() => _NuqlaRuntimeAppState();
}

class _NuqlaRuntimeAppState extends State<NuqlaRuntimeApp> {
  late final AppDependencies dependencies;
  @override
  void initState() {
    super.initState();
    dependencies = widget.dependencies ?? AppDependencies(role: widget.role);
    dependencies.auth.restore();
  }

  @override
  void dispose() {
    if (widget.dependencies == null) dependencies.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => ListenableBuilder(
    listenable: dependencies.auth,
    builder: (_, _) {
      final session = dependencies.auth.session;
      return _SessionDesignApp(
        key: ValueKey(session?.actorId ?? 'signed-out'),
        dependencies: dependencies,
        role: widget.role,
        screens: widget.screens,
        start: session == null ? widget.start : widget.home,
      );
    },
  );
}

class _SessionDesignApp extends StatefulWidget {
  const _SessionDesignApp({
    super.key,
    required this.dependencies,
    required this.role,
    required this.screens,
    required this.start,
  });
  final AppDependencies dependencies;
  final String role;
  final Map<int, ScreenSpec> screens;
  final int start;
  @override
  State<_SessionDesignApp> createState() => _SessionDesignAppState();
}

class _SessionDesignAppState extends State<_SessionDesignApp> {
  late final runtime = OriginalDesignRuntime(widget.role, widget.dependencies);
  @override
  void dispose() {
    runtime.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => NuqlaNavigationApp(
    role: widget.role,
    screens: widget.screens,
    start: widget.start,
    reviewMode: false,
    runtime: runtime,
  );
}
