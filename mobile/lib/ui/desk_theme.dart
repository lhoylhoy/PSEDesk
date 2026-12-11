import 'package:material_ui/material_ui.dart';

import '../core/plain_advice.dart';

/// The desk's palette, ported from the terminal's `@theme` tokens.
///
/// One semantic channel per meaning, and every one of them is paired with a word
/// or a glyph in the UI — colour is never the only channel a figure carries.
/// The accents are not the exact inverted Tailwind tokens the web uses: a light
/// surface needs a darker accent to keep AA contrast, so the light set is darkened
/// on purpose rather than flipped.
@immutable
class DeskColors extends ThemeExtension<DeskColors> {
  const DeskColors({
    required this.page,
    required this.surface,
    required this.surfaceHigh,
    required this.line,
    required this.textPrimary,
    required this.textMuted,
    required this.textSubtle,
    required this.textFaint,
    required this.positive,
    required this.caution,
    required this.negative,
    required this.info,
  });

  final Color page;
  final Color surface;
  final Color surfaceHigh;
  final Color line;
  final Color textPrimary;
  final Color textMuted;
  final Color textSubtle;
  final Color textFaint;
  final Color positive;
  final Color caution;
  final Color negative;
  final Color info;

  static const DeskColors dark = DeskColors(
    page: Color(0xFF05080D),
    surface: Color(0xFF0B1119),
    surfaceHigh: Color(0xFF0E1620),
    line: Color(0xFF1E2D3D),
    textPrimary: Color(0xFFEAF0F8),
    textMuted: Color(0xFFBAC7D8),
    textSubtle: Color(0xFF8698AD),
    textFaint: Color(0xFF74869C),
    positive: Color(0xFF3CE6A8),
    caution: Color(0xFFF4C15A),
    negative: Color(0xFFFF6F8B),
    info: Color(0xFF5CC0FF),
  );

  static const DeskColors light = DeskColors(
    page: Color(0xFFF3F6FA),
    surface: Color(0xFFFFFFFF),
    surfaceHigh: Color(0xFFEEF2F7),
    line: Color(0xFFD5DEE8),
    textPrimary: Color(0xFF0B1119),
    textMuted: Color(0xFF3D4D61),
    textSubtle: Color(0xFF5C6E84),
    textFaint: Color(0xFF6B7C92),
    positive: Color(0xFF0B7A55),
    caution: Color(0xFF8A5A06),
    negative: Color(0xFFB3213C),
    info: Color(0xFF0A5F92),
  );

  static DeskColors of(BuildContext context) {
    return Theme.of(context).extension<DeskColors>() ?? dark;
  }

  Color tone(DeskTone value) {
    return switch (value) {
      DeskTone.positive => positive,
      DeskTone.caution => caution,
      DeskTone.negative => negative,
      DeskTone.info => info,
      DeskTone.neutral => textMuted,
    };
  }

  @override
  DeskColors copyWith({
    Color? page,
    Color? surface,
    Color? surfaceHigh,
    Color? line,
    Color? textPrimary,
    Color? textMuted,
    Color? textSubtle,
    Color? textFaint,
    Color? positive,
    Color? caution,
    Color? negative,
    Color? info,
  }) {
    return DeskColors(
      page: page ?? this.page,
      surface: surface ?? this.surface,
      surfaceHigh: surfaceHigh ?? this.surfaceHigh,
      line: line ?? this.line,
      textPrimary: textPrimary ?? this.textPrimary,
      textMuted: textMuted ?? this.textMuted,
      textSubtle: textSubtle ?? this.textSubtle,
      textFaint: textFaint ?? this.textFaint,
      positive: positive ?? this.positive,
      caution: caution ?? this.caution,
      negative: negative ?? this.negative,
      info: info ?? this.info,
    );
  }

  @override
  DeskColors lerp(ThemeExtension<DeskColors>? other, double t) {
    if (other is! DeskColors) {
      return this;
    }

    return DeskColors(
      page: Color.lerp(page, other.page, t) ?? page,
      surface: Color.lerp(surface, other.surface, t) ?? surface,
      surfaceHigh: Color.lerp(surfaceHigh, other.surfaceHigh, t) ?? surfaceHigh,
      line: Color.lerp(line, other.line, t) ?? line,
      textPrimary: Color.lerp(textPrimary, other.textPrimary, t) ?? textPrimary,
      textMuted: Color.lerp(textMuted, other.textMuted, t) ?? textMuted,
      textSubtle: Color.lerp(textSubtle, other.textSubtle, t) ?? textSubtle,
      textFaint: Color.lerp(textFaint, other.textFaint, t) ?? textFaint,
      positive: Color.lerp(positive, other.positive, t) ?? positive,
      caution: Color.lerp(caution, other.caution, t) ?? caution,
      negative: Color.lerp(negative, other.negative, t) ?? negative,
      info: Color.lerp(info, other.info, t) ?? info,
    );
  }
}

/// Builds the app theme for one brightness.
///
/// The terminal flips its palette at 06:00 and 18:00 local time; the app follows the
/// platform's own appearance instead, because a phone already carries a light/dark
/// preference and overriding it at noon would fight the OS. The numbers never change
/// with the palette — only the surface ramp does.
ThemeData buildDeskTheme(Brightness brightness) {
  final desk = brightness == Brightness.dark
      ? DeskColors.dark
      : DeskColors.light;
  final base = ThemeData(
    brightness: brightness,
    useMaterial3: true,
    colorScheme: ColorScheme.fromSeed(
      seedColor: desk.info,
      brightness: brightness,
      surface: desk.surface,
    ),
  );

  return base.copyWith(
    scaffoldBackgroundColor: desk.page,
    canvasColor: desk.page,
    dividerColor: desk.line,
    extensions: <ThemeExtension<dynamic>>[desk],
    appBarTheme: AppBarTheme(
      backgroundColor: desk.page,
      surfaceTintColor: Colors.transparent,
      foregroundColor: desk.textPrimary,
      elevation: 0,
      centerTitle: false,
      titleTextStyle: TextStyle(
        color: desk.textPrimary,
        fontSize: 16,
        fontWeight: FontWeight.w600,
        letterSpacing: -0.2,
      ),
    ),
    textTheme: base.textTheme
        .apply(bodyColor: desk.textPrimary, displayColor: desk.textPrimary)
        .copyWith(
          titleLarge: TextStyle(
            fontSize: 20,
            fontWeight: FontWeight.w600,
            letterSpacing: -0.3,
            color: desk.textPrimary,
          ),
          titleMedium: TextStyle(
            fontSize: 15,
            fontWeight: FontWeight.w600,
            color: desk.textPrimary,
          ),
          bodyMedium: TextStyle(
            fontSize: 13,
            height: 1.5,
            color: desk.textMuted,
          ),
          bodySmall: TextStyle(
            fontSize: 12,
            height: 1.45,
            color: desk.textSubtle,
          ),
          labelSmall: TextStyle(
            fontSize: 11,
            fontWeight: FontWeight.w600,
            letterSpacing: 0.6,
            color: desk.textSubtle,
          ),
        ),
    cardTheme: CardThemeData(
      color: desk.surface,
      surfaceTintColor: Colors.transparent,
      elevation: 0,
      margin: EdgeInsets.zero,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(14),
        side: BorderSide(color: desk.line),
      ),
    ),
    chipTheme: base.chipTheme.copyWith(
      side: BorderSide(color: desk.line),
      backgroundColor: desk.surfaceHigh,
      labelStyle: TextStyle(fontSize: 12, color: desk.textMuted),
    ),
    bottomSheetTheme: BottomSheetThemeData(
      backgroundColor: desk.surface,
      surfaceTintColor: Colors.transparent,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(20)),
      ),
    ),
    inputDecorationTheme: InputDecorationTheme(
      filled: true,
      fillColor: desk.surfaceHigh,
      border: OutlineInputBorder(
        borderRadius: BorderRadius.circular(10),
        borderSide: BorderSide(color: desk.line),
      ),
      enabledBorder: OutlineInputBorder(
        borderRadius: BorderRadius.circular(10),
        borderSide: BorderSide(color: desk.line),
      ),
      hintStyle: TextStyle(color: desk.textFaint, fontSize: 13),
    ),
    snackBarTheme: SnackBarThemeData(
      backgroundColor: desk.surfaceHigh,
      contentTextStyle: TextStyle(color: desk.textMuted, fontSize: 13),
      behavior: SnackBarBehavior.floating,
    ),
    progressIndicatorTheme: ProgressIndicatorThemeData(color: desk.info),
  );
}
