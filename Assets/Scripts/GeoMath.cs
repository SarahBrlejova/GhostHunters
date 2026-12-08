using System;

// Distances and directions between GPS coordinates
public static class GeoMath
{
    const double EarthRadius = 6371000.0;

    static double Rad(double deg) => deg * Math.PI / 180.0;
    static double Deg(double rad) => rad * 180.0 / Math.PI;

    // Metres between two points
    public static double Distance(double lat1, double lon1, double lat2, double lon2)
    {
        double dLat = Rad(lat2 - lat1), dLon = Rad(lon2 - lon1);
        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                 + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * EarthRadius * Math.Asin(Math.Sqrt(a));
    }

    // Direction from the first point to the second, 0 = north, 90 = east
    public static double Bearing(double lat1, double lon1, double lat2, double lon2)
    {
        double dLon = Rad(lon2 - lon1);
        double y = Math.Sin(dLon) * Math.Cos(Rad(lat2));
        double x = Math.Cos(Rad(lat1)) * Math.Sin(Rad(lat2)) - Math.Sin(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Cos(dLon);
        return (Deg(Math.Atan2(y, x)) + 360.0) % 360.0;
    }

    // The point a given number of metres north and east of another point
    public static void Offset(double lat, double lon, double north, double east, out double newLat, out double newLon)
    {
        newLat = lat + Deg(north / EarthRadius);
        newLon = lon + Deg(east / (EarthRadius * Math.Cos(Rad(lat))));
    }
}
