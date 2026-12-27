namespace LageBuch.AppLogic.Services.Map.Signs;

/// <summary>One step of drawing a sign, on a grid of <see cref="SignDefinition.GridSize"/> units each way.</summary>
public abstract record SignPart;

/// <summary>A shape as SVG path data, outlined, filled or both.</summary>
public sealed record SignShape(string Path, SignInk Stroke = SignInk.None, SignInk Fill = SignInk.None, double Thickness = 9) : SignPart;

/// <summary>A short text such as "Ex", centred on a point of the grid.</summary>
public sealed record SignText(string Text, double CenterX, double CenterY, double Size, SignInk Ink) : SignPart;
