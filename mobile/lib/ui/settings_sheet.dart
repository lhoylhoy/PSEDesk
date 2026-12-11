import 'package:material_ui/material_ui.dart';

import '../data/api_config.dart';
import '../data/desk_api.dart';
import '../data/desk_api_exception.dart';
import 'desk_theme.dart';

/// Where the reader points the app, and the one secret it can send.
///
/// The sheet exists because the loopback default is right for the normal case (desk
/// on this machine) and wrong for every other case, and a phone cannot recompile a
/// `--dart-define`. *Test connection* pings `/health` with the values **in the
/// fields**, not the saved ones, so a typo is caught before the desk is repointed.
Future<void> showDeskSettingsSheet(
  BuildContext context, {
  required DeskApi api,
  required ValueChanged<DeskApi> onSave,
}) {
  return showModalBottomSheet<void>(
    context: context,
    isScrollControlled: true,
    useSafeArea: true,
    showDragHandle: true,
    builder: (sheetContext) => _SettingsSheet(api: api, onSave: onSave),
  );
}

class _SettingsSheet extends StatefulWidget {
  const _SettingsSheet({required this.api, required this.onSave});

  final DeskApi api;
  final ValueChanged<DeskApi> onSave;

  @override
  State<_SettingsSheet> createState() => _SettingsSheetState();
}

class _SettingsSheetState extends State<_SettingsSheet> {
  late final TextEditingController _baseUrl = TextEditingController(
    text: widget.api.config.baseUrl,
  );
  late final TextEditingController _operatorKey = TextEditingController(
    text: widget.api.config.operatorKey,
  );

  bool _testing = false;
  bool _obscure = true;
  String? _result;
  bool _resultOk = false;

  @override
  void dispose() {
    _baseUrl.dispose();
    _operatorKey.dispose();
    super.dispose();
  }

  ApiConfig get _candidate {
    return ApiConfig(
      baseUrl: ApiConfig.normaliseBaseUrl(_baseUrl.text),
      operatorKey: _operatorKey.text.trim(),
    );
  }

  Future<void> _test() async {
    final probe = DeskApi(
      config: _candidate,
      timeout: const Duration(seconds: 12),
    );
    setState(() {
      _testing = true;
      _result = null;
    });

    String message;
    var ok = false;
    try {
      await probe.ping();
      ok = true;
      message = 'The desk answered at ${probe.config.baseUrl}.';
    } on DeskApiException catch (error) {
      message = '${error.friendlyTitle} — ${error.friendlyMessage}';
    } finally {
      probe.close();
    }

    if (!mounted) {
      return;
    }

    setState(() {
      _testing = false;
      _resultOk = ok;
      _result = message;
    });
  }

  void _save() {
    final next = DeskApi(config: _candidate);
    widget.api.close();
    widget.onSave(next);
    Navigator.of(context).pop();
  }

  @override
  Widget build(BuildContext context) {
    final desk = DeskColors.of(context);
    final labelStyle = TextStyle(
      fontSize: 11,
      fontWeight: FontWeight.w600,
      letterSpacing: 0.6,
      color: desk.textFaint,
    );

    return Padding(
      padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
      child: SingleChildScrollView(
        padding: const EdgeInsets.fromLTRB(20, 0, 20, 28),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: <Widget>[
            Text(
              'Desk settings',
              style: TextStyle(
                fontSize: 18,
                fontWeight: FontWeight.w600,
                color: desk.textPrimary,
              ),
            ),
            const SizedBox(height: 6),
            Text(
              'The API ships in PersonalLocal mode, so it only answers this machine. '
              'Loopback is therefore the default; change it only when the desk runs '
              'somewhere else on purpose.',
              style: TextStyle(
                fontSize: 12,
                height: 1.5,
                color: desk.textMuted,
              ),
            ),
            const SizedBox(height: 16),
            Text('API BASE URL', style: labelStyle),
            const SizedBox(height: 6),
            TextField(
              controller: _baseUrl,
              keyboardType: TextInputType.url,
              autocorrect: false,
              decoration: const InputDecoration(
                hintText: ApiConfig.defaultBaseUrl,
                prefixIcon: Icon(Icons.dns_outlined, size: 18),
              ),
            ),
            const SizedBox(height: 6),
            Text(
              'Also settable at build time with '
              '--dart-define=PSEDESK_API_BASE_URL=https://…',
              style: TextStyle(
                fontSize: 11,
                height: 1.4,
                color: desk.textFaint,
              ),
            ),
            const SizedBox(height: 16),
            Text('SHARED OPERATOR KEY', style: labelStyle),
            const SizedBox(height: 6),
            TextField(
              controller: _operatorKey,
              obscureText: _obscure,
              autocorrect: false,
              enableSuggestions: false,
              decoration: InputDecoration(
                hintText: 'Blank for a personal desk',
                prefixIcon: const Icon(Icons.vpn_key_outlined, size: 18),
                suffixIcon: IconButton(
                  tooltip: _obscure ? 'Show the key' : 'Hide the key',
                  icon: Icon(
                    _obscure
                        ? Icons.visibility_outlined
                        : Icons.visibility_off_outlined,
                    size: 18,
                  ),
                  onPressed: () => setState(() => _obscure = !_obscure),
                ),
              ),
            ),
            const SizedBox(height: 6),
            Text(
              'Sent as X-Operator-Key on every request. A personal deployment leaves it blank, '
              'which sends no header at all.',
              style: TextStyle(
                fontSize: 11,
                height: 1.4,
                color: desk.textFaint,
              ),
            ),
            if (_result != null) ...<Widget>[
              const SizedBox(height: 14),
              Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: <Widget>[
                  Icon(
                    _resultOk
                        ? Icons.check_circle_outline
                        : Icons.error_outline,
                    size: 16,
                    color: _resultOk ? desk.positive : desk.caution,
                  ),
                  const SizedBox(width: 6),
                  Expanded(
                    child: Text(
                      _result!,
                      style: TextStyle(
                        fontSize: 12,
                        height: 1.5,
                        color: desk.textMuted,
                      ),
                    ),
                  ),
                ],
              ),
            ],
            const SizedBox(height: 18),
            Row(
              children: <Widget>[
                Expanded(
                  child: OutlinedButton(
                    onPressed: _testing ? null : _test,
                    child: Padding(
                      padding: const EdgeInsets.symmetric(vertical: 10),
                      child: Text(_testing ? 'Testing…' : 'Test connection'),
                    ),
                  ),
                ),
                const SizedBox(width: 10),
                Expanded(
                  child: FilledButton(
                    onPressed: _testing ? null : _save,
                    child: const Padding(
                      padding: EdgeInsets.symmetric(vertical: 10),
                      child: Text('Save and reload'),
                    ),
                  ),
                ),
              ],
            ),
            const SizedBox(height: 8),
            Text(
              'Saving forgets every book loaded from the old address and reads the desk again, '
              'so no figure is ever shown against the wrong origin.',
              style: TextStyle(
                fontSize: 11,
                height: 1.45,
                color: desk.textFaint,
              ),
            ),
          ],
        ),
      ),
    );
  }
}
