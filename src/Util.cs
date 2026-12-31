using System.Globalization;

namespace NitSnap;

/// Interface language: English or Russian, picked from Windows or from the tray menu.
static class L
{
    public static bool Russian;
    public static string T(string en, string ru) => Russian ? ru : en;
    public static void Use(string setting) =>
        Russian = setting == "ru" || setting != "en" && CultureInfo.CurrentUICulture.TwoLetterISOLanguageName is "ru" or "be" or "uk" && setting != "en";
}

/// Small helpers that .NET Framework lacks.
static class U
{
    public static readonly Random Rnd = new();
    public static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;
    public static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    public static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;

    /// IEEE half precision to float.
    public static float Half(ushort h)
    {
        int s = h >> 15, e = (h >> 10) & 31, m = h & 1023;
        double v = e == 0 ? m * Math.Pow(2, -24) : e == 31 ? (m == 0 ? double.PositiveInfinity : double.NaN) : (1 + m / 1024.0) * Math.Pow(2, e - 15);
        return (float)(s == 1 ? -v : v);
    }
}
