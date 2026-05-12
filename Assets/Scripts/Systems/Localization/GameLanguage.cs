using UnityEngine;

public enum GameLanguage
{
    English = 0,
    SimplifiedChinese = 1
}

public static class GameLanguageUtility
{
    public const string EnglishCode = "en";
    public const string SimplifiedChineseCode = "zh-Hans";

    public static GameLanguage GetDefaultLanguage()
    {
        return Application.systemLanguage switch
        {
            SystemLanguage.ChineseSimplified => GameLanguage.SimplifiedChinese,
            SystemLanguage.Chinese => GameLanguage.SimplifiedChinese,
            _ => GameLanguage.English
        };
    }

    public static bool TryParse(string code, out GameLanguage language)
    {
        switch (NormalizeCode(code))
        {
            case "en":
            case "en-us":
            case "en-gb":
                language = GameLanguage.English;
                return true;
            case "zh":
            case "zh-cn":
            case "zh-hans":
            case "chs":
            case "cn":
                language = GameLanguage.SimplifiedChinese;
                return true;
            default:
                language = GetDefaultLanguage();
                return false;
        }
    }

    public static GameLanguage ParseOrDefault(string code, GameLanguage fallback)
    {
        return TryParse(code, out GameLanguage language) ? language : fallback;
    }

    public static string ToCode(GameLanguage language)
    {
        return language switch
        {
            GameLanguage.SimplifiedChinese => SimplifiedChineseCode,
            _ => EnglishCode
        };
    }

    private static string NormalizeCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return string.Empty;

        return code.Trim().Replace('_', '-').ToLowerInvariant();
    }
}
