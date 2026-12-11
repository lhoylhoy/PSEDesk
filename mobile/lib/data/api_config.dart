/// Where the desk API lives, and the shared operator key for a licensed deployment.
///
/// The default is **loopback**, deliberately. The API ships with
/// `Compliance:DeploymentMode = PersonalLocal`, which answers `403` to every
/// non-loopback caller, so a phone on Wi-Fi cannot read a laptop's desk unless the
/// operator changes that posture on purpose. Point the app at another origin with
/// `--dart-define=PSEDESK_API_BASE_URL=https://…` or from the in-app settings sheet.
class ApiConfig {
  const ApiConfig({required this.baseUrl, this.operatorKey = ''});

  final String baseUrl;

  /// Blank (the personal default) adds no header, so the local desk behaves as before.
  final String operatorKey;

  /// The desk's own default: the API process this app is talking to.
  static const String defaultBaseUrl = 'http://127.0.0.1:5236';

  static const String _baseUrlFromEnvironment = String.fromEnvironment(
    'PSEDESK_API_BASE_URL',
    defaultValue: defaultBaseUrl,
  );

  static const String _operatorKeyFromEnvironment = String.fromEnvironment(
    'PSEDESK_OPERATOR_API_KEY',
  );

  factory ApiConfig.fromEnvironment() {
    return ApiConfig(
      baseUrl: normaliseBaseUrl(_baseUrlFromEnvironment),
      operatorKey: _operatorKeyFromEnvironment.trim(),
    );
  }

  ApiConfig copyWith({String? baseUrl, String? operatorKey}) {
    return ApiConfig(
      baseUrl: normaliseBaseUrl(baseUrl ?? this.baseUrl),
      operatorKey: (operatorKey ?? this.operatorKey).trim(),
    );
  }

  /// Trims and drops trailing slashes; a blank value falls back to loopback rather
  /// than producing requests against an empty origin.
  static String normaliseBaseUrl(String value) {
    final trimmed = value.trim();
    if (trimmed.isEmpty) {
      return defaultBaseUrl;
    }

    return trimmed.replaceAll(RegExp(r'/+$'), '');
  }

  Uri uri(String path) => Uri.parse('$baseUrl$path');
}
