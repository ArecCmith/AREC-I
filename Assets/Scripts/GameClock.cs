using System;

// O'yin taqvimi: 2027.01.01 08:00 dan boshlanadi
public static class GameClock
{
    public static readonly DateTime Start = new DateTime(2027, 1, 1, 8, 0, 0);

    public static DateTime At(float days) { return Start.AddMinutes(days * 1440.0); }

    public static string Format(float days) { return At(days).ToString("yyyy.MM.dd  HH:mm"); }

    public static int Month(float days) { return At(days).Month; }
}