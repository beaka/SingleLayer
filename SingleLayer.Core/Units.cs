namespace SingleLayer.Core;

public enum SizeUnit { Millimeters, Inches }

public readonly record struct Size(double Value, SizeUnit Unit)
{
    public const double InternalDpi = 200.0;

    public static Size Mm(double value) => new(value, SizeUnit.Millimeters);
    public static Size Inches(double value) => new(value, SizeUnit.Inches);

    public double ToPixels() => Unit switch
    {
        SizeUnit.Inches => Value * InternalDpi,
        SizeUnit.Millimeters => (Value / 25.4) * InternalDpi,
        _ => throw new ArgumentOutOfRangeException()
    };

    public static Size FromPixels(double pixels, SizeUnit targetUnit) => targetUnit switch
    {
        SizeUnit.Inches => Inches(pixels / InternalDpi),
        SizeUnit.Millimeters => Mm((pixels / InternalDpi) * 25.4),
        _ => throw new ArgumentOutOfRangeException()
    };
}

public readonly record struct Point2D(double X, double Y)
{
    public Point2D SnapTo(double gridStepPixels)
    {
        if (gridStepPixels <= 0) return this;
        return new Point2D(
            Math.Round(X / gridStepPixels) * gridStepPixels,
            Math.Round(Y / gridStepPixels) * gridStepPixels
        );
    }
}
