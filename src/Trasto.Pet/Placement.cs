using System.Text.Json;

namespace Trasto.Pet;

// Store the visual centre, not the transparent rectangle containing the speech bubble.
internal sealed record PetPlace(int? X = null, int? Y = null, bool Left = false,
    bool AlwaysAbove = true, bool Fixed = false, int SizeIndex = 1, int PinIndex = 0,
    bool? ReducedMotion = null, bool Alerts = true, bool Spanish = false)
{
    [System.Text.Json.Serialization.JsonIgnore]
    internal Point? Centre => X is int x && Y is int y ? new Point(x,y) : null;

    internal static PetPlace Read(string path)
    {
        try
        {
            if (new FileInfo(path) is { Exists: true, Length: <= 1024 })
            {
                var place = JsonSerializer.Deserialize<PetPlace>(File.ReadAllText(path));
                if (place != null && place.X.HasValue == place.Y.HasValue &&
                    Math.Abs((long)(place.X ?? 0)) <= 1000000 && Math.Abs((long)(place.Y ?? 0)) <= 1000000)
                    return place with
                    {
                        SizeIndex = place.SizeIndex is >= 0 and <= 2 ? place.SizeIndex : 1,
                        PinIndex = place.PinIndex is >= 0 and <= 3 ? place.PinIndex : 0
                    };
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }

    internal float Scale => SizeIndex switch { 0 => .75f, 2 => 1.4f, _ => 1f };
    internal Pin Badge => PinIndex switch { 2 => Pin.Star, 3 => Pin.Spiral, _ => Pin.None };

    internal bool Save(string path)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                JsonSerializer.Serialize(stream,this);
            File.Move(temp,path,true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return false;
        }
    }

    internal static bool PastThreshold(Point start, Point now, Size threshold) =>
        Math.Abs(start.X-now.X) >= Math.Max(3,threshold.Width/2) ||
        Math.Abs(start.Y-now.Y) >= Math.Max(3,threshold.Height/2);

    internal static int Px(float units,float scale) => (int)Math.Round(units*scale);
    static int Fit(int n,int min,int max) => Math.Clamp(n,min,Math.Max(min,max));

    internal Point Origin(Rectangle area,float scale)
    {
        int U(int n) => Px(n,scale);
        Point centre = Centre ?? new Point(Left ? area.Left+U(162) : area.Right-U(162),area.Bottom-U(99));
        return new(Fit(centre.X-U(150),area.Left-U(58),area.Right-U(242)),
                   Fit(centre.Y-U(209),area.Top-U(108),area.Bottom-U(296)));
    }

    internal static Point CentreAt(Point origin,float scale) =>
        new(origin.X+Px(150,scale),origin.Y+Px(209,scale));

    internal static Point Balloon(Point origin,Rectangle area,float scale)
    {
        int width = (int)Math.Ceiling(300*scale), height = (int)Math.Ceiling(121*scale);
        int y = origin.Y < area.Top ? origin.Y+Px(296,scale) : origin.Y;
        return new(Fit(origin.X,area.Left,area.Right-width),Fit(y,area.Top,area.Bottom-height));
    }

    internal static Point MenuAt(Point centre,Rectangle area,float scale,Size size)
    {
        int gap = Px(92,scale);
        int x = centre.X < area.Left + area.Width/2 ? centre.X+gap : centre.X-gap-size.Width;
        return new(Fit(x,area.Left,area.Right-size.Width),
                   Fit(centre.Y+Px(77,scale)-size.Height,area.Top,area.Bottom-size.Height));
    }
}
