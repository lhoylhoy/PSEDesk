import 'package:material_ui/material_ui.dart';

import 'ui/desk_theme.dart';
import 'ui/legal_gate.dart';

/// The app shell: theme, the legal gate, and the desk itself.
///
/// The gate is state here rather than in the home page so nothing behind it can
/// render before the terms are accepted.
class DeskApp extends StatefulWidget {
  const DeskApp({super.key, required this.homeBuilder});

  /// Builds the desk once the gate is accepted. Injected so the widget test can
  /// swap the whole API surface for a fake.
  final WidgetBuilder homeBuilder;

  @override
  State<DeskApp> createState() => _DeskAppState();
}

class _DeskAppState extends State<DeskApp> {
  bool _accepted = false;

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'PSE Signal Desk',
      debugShowCheckedModeBanner: false,
      theme: buildDeskTheme(Brightness.light),
      darkTheme: buildDeskTheme(Brightness.dark),
      themeMode: ThemeMode.system,
      home: _accepted
          ? widget.homeBuilder(context)
          : LegalGateHost(onAccept: () => setState(() => _accepted = true)),
    );
  }
}

/// Small indirection so `app.dart` does not import the gate's implementation detail.
class LegalGateHost extends StatelessWidget {
  const LegalGateHost({super.key, required this.onAccept});

  final VoidCallback onAccept;

  @override
  Widget build(BuildContext context) => LegalGatePage(onAccept: onAccept);
}
