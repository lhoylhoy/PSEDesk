import 'package:material_ui/material_ui.dart';

import 'app.dart';
import 'data/api_config.dart';
import 'data/desk_api.dart';
import 'ui/desk_home_page.dart';

/// Boots the reader.
///
/// Three decisions live here and nowhere else: the API origin comes from the
/// environment ([ApiConfig.fromEnvironment], loopback by default), there is exactly
/// one [DeskApi] for the process, and nothing runs before the legal gate is accepted
/// because [DeskApp] owns that gate.
void main() {
  WidgetsFlutterBinding.ensureInitialized();
  final api = DeskApi(config: ApiConfig.fromEnvironment());
  runApp(DeskApp(homeBuilder: (context) => DeskHomePage(api: api)));
}
