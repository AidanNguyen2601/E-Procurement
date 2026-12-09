import 'package:material_ui/material_ui.dart';

/// Màu phụ thuộc giao diện sáng / tối.
class Palette {
  const Palette._(
      {required this.background,
      required this.surface,
      required this.border,
      required this.ink,
      required this.muted,
      required this.brandSoft,
      required this.brandText,
      required this.brightness});
  final Color background, surface, border, ink, muted, brandSoft, brandText;
  final Brightness brightness;

  static const light = Palette._(
      background: Color(0xFFF4F5FB),
      surface: Color(0xFFFFFFFF),
      border: Color(0xFFE6E8F2),
      ink: Color(0xFF14152B),
      muted: Color(0xFF6B6F85),
      brandSoft: Color(0xFFEEF0FF),
      brandText: Color(0xFF1E1B4B),
      brightness: Brightness.light);

  static const dark = Palette._(
      background: Color(0xFF0E0F1C),
      surface: Color(0xFF191A2C),
      border: Color(0xFF2C2E47),
      ink: Color(0xFFECECF7),
      muted: Color(0xFF9EA2BC),
      brandSoft: Color(0xFF26275A),
      brandText: Color(0xFFC7CAFF),
      brightness: Brightness.dark);
}

/// Bảng màu đồng bộ với web: chàm làm màu chính, xanh đậm cho thanh đầu trang.
/// Các màu phụ thuộc giao diện sáng / tối là getter đọc [dark] (đặt ở gốc ứng dụng theo giao diện đang dùng).
abstract final class AppColors {
  static bool dark = false;
  static Palette get _p => dark ? Palette.dark : Palette.light;

  static const brand = Color(0xFF4F46E5);
  static const brandDark = Color(0xFF1E1B4B);
  static Color get brandSoft => _p.brandSoft;

  /// Chữ nhấn (số tiền…): chàm đậm ở nền sáng, chàm nhạt ở nền tối.
  static Color get brandText => _p.brandText;
  static Color get background => _p.background;
  static Color get surface => _p.surface;
  static Color get border => _p.border;
  static Color get ink => _p.ink;
  static Color get muted => _p.muted;

  static const success = Color(0xFF0F8A5F);
  static const warning = Color(0xFFB45309);
  static const danger = Color(0xFFC0262D);
  static const info = Color(0xFF1D6FD6);

  static const headerGradient = LinearGradient(
    begin: Alignment.topLeft,
    end: Alignment.bottomRight,
    colors: [brandDark, Color(0xFF3730A3), brand],
  );
}

ThemeData buildTheme({bool dark = false}) {
  final p = dark ? Palette.dark : Palette.light;
  const radius = 14.0;
  OutlineInputBorder input(Color color, [double width = 1]) => OutlineInputBorder(
        borderRadius: BorderRadius.circular(radius),
        borderSide: BorderSide(color: color, width: width),
      );
  final buttonShape = RoundedRectangleBorder(borderRadius: BorderRadius.circular(radius));
  const buttonText = TextStyle(fontFamily: 'BeVietnamPro', fontSize: 15, fontWeight: FontWeight.w600);

  final base = ThemeData(
    fontFamily: 'BeVietnamPro',
    brightness: p.brightness,
    colorScheme: ColorScheme.fromSeed(seedColor: AppColors.brand, brightness: p.brightness).copyWith(
      primary: dark ? const Color(0xFF8B85FF) : AppColors.brand,
      surface: p.surface,
      onSurface: p.ink,
      onSurfaceVariant: p.muted,
      error: dark ? const Color(0xFFFF7A80) : AppColors.danger,
      outlineVariant: p.border,
    ),
  );

  return base.copyWith(
    scaffoldBackgroundColor: p.background,
    appBarTheme: AppBarTheme(
      backgroundColor: p.background,
      foregroundColor: p.ink,
      elevation: 0,
      scrolledUnderElevation: 0,
      centerTitle: false,
      titleTextStyle: TextStyle(fontFamily: 'BeVietnamPro', fontSize: 17, fontWeight: FontWeight.w600, color: p.ink),
    ),
    cardTheme: CardThemeData(
      color: p.surface,
      elevation: 0,
      margin: const EdgeInsets.only(bottom: 10),
      clipBehavior: Clip.antiAlias,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(18),
        side: BorderSide(color: p.border),
      ),
    ),
    inputDecorationTheme: InputDecorationTheme(
      filled: true,
      fillColor: p.surface,
      contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 15),
      border: input(p.border),
      enabledBorder: input(p.border),
      focusedBorder: input(AppColors.brand, 1.6),
      labelStyle: TextStyle(color: p.muted),
    ),
    filledButtonTheme: FilledButtonThemeData(
      style: FilledButton.styleFrom(minimumSize: const Size(64, 50), shape: buttonShape, textStyle: buttonText),
    ),
    outlinedButtonTheme: OutlinedButtonThemeData(
      style: OutlinedButton.styleFrom(
        minimumSize: const Size(64, 50),
        shape: buttonShape,
        textStyle: buttonText,
        side: BorderSide(color: p.border),
        backgroundColor: p.surface,
      ),
    ),
    navigationBarTheme: NavigationBarThemeData(
      backgroundColor: p.surface,
      indicatorColor: p.brandSoft,
      elevation: 0,
      height: 68,
      iconTheme: WidgetStateProperty.resolveWith(
          (states) => IconThemeData(color: states.contains(WidgetState.selected) ? AppColors.brand : p.muted)),
      labelTextStyle: WidgetStateProperty.resolveWith((states) => TextStyle(
            fontFamily: 'BeVietnamPro',
            fontSize: 12,
            fontWeight: states.contains(WidgetState.selected) ? FontWeight.w600 : FontWeight.w500,
            color: states.contains(WidgetState.selected) ? AppColors.brand : p.muted,
          )),
    ),
    bottomSheetTheme: BottomSheetThemeData(
      backgroundColor: p.surface,
      shape: const RoundedRectangleBorder(borderRadius: BorderRadius.vertical(top: Radius.circular(24))),
    ),
    snackBarTheme: SnackBarThemeData(
      behavior: SnackBarBehavior.floating,
      backgroundColor: dark ? const Color(0xFF34365C) : AppColors.brandDark,
      shape: buttonShape,
    ),
    dividerTheme: DividerThemeData(color: p.border, space: 1, thickness: 1),
  );
}
