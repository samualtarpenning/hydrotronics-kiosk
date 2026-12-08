using Avalonia.Media;

namespace HydrotronicsKiosk.Theme;

public static class Palette
{
    public static readonly Color Soil = Color.Parse("#08110D");
    public static readonly Color SoilRaised = Color.Parse("#12211A");
    public static readonly Color Leaf = Color.Parse("#1A3C2C");
    public static readonly Color LeafBright = Color.Parse("#2E7D4F");
    public static readonly Color LeafSoft = Color.Parse("#A9D4BE");
    public static readonly Color Cream = Color.Parse("#F6E7C8");
    public static readonly Color CreamDim = Color.Parse("#C9B89A");
    public static readonly Color Strawberry = Color.Parse("#E23A48");
    public static readonly Color StrawberryDeep = Color.Parse("#9E1E2C");
    public static readonly Color Line = Color.Parse("#2A4638");
    public static readonly Color Track = Color.Parse("#0C1914");

    public static readonly SolidColorBrush SoilBrush = new(Soil);
    public static readonly SolidColorBrush SoilRaisedBrush = new(SoilRaised);
    public static readonly SolidColorBrush LeafBrush = new(Leaf);
    public static readonly SolidColorBrush LeafBrightBrush = new(LeafBright);
    public static readonly SolidColorBrush LeafSoftBrush = new(LeafSoft);
    public static readonly SolidColorBrush CreamBrush = new(Cream);
    public static readonly SolidColorBrush CreamDimBrush = new(CreamDim);
    public static readonly SolidColorBrush StrawberryBrush = new(Strawberry);
    public static readonly SolidColorBrush StrawberryDeepBrush = new(StrawberryDeep);
    public static readonly SolidColorBrush LineBrush = new(Line);
    public static readonly SolidColorBrush TrackBrush = new(Track);
}
