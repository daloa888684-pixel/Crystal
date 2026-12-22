using S = ServerPackets;

namespace Server.MirEnvir;

public partial class Map
{
    private WeatherSetting? _scriptWeather;
    private long _scriptWeatherUntil;

    internal WeatherSetting CurrentWeather =>
        _scriptWeather.HasValue && (_scriptWeatherUntil == 0 || Envir.Time < _scriptWeatherUntil)
            ? _scriptWeather.Value : Info.WeatherParticles;

    internal void ApplyScriptWeather(int effect, int seconds)
    {
        _scriptWeather = effect switch
        {
            1 => WeatherSetting.YellowEmber,
            2 => WeatherSetting.PurpleLeaves,
            3 => WeatherSetting.Snow,
            _ => WeatherSetting.None,
        };
        _scriptWeatherUntil = seconds == 0 ? 0 : Envir.Time + seconds * 1000L;
        SendScriptWeather(CurrentWeather);
    }

    private void ProcessScriptWeather()
    {
        if (!_scriptWeather.HasValue || _scriptWeatherUntil == 0 || Envir.Time < _scriptWeatherUntil) return;
        _scriptWeather = null;
        _scriptWeatherUntil = 0;
        SendScriptWeather(Info.WeatherParticles);
    }

    private void SendScriptWeather(WeatherSetting weather)
    {
        foreach (var player in Players)
        {
            if (player.Connection?.SupportsScriptMapWeather == true)
                player.Enqueue(new S.ScriptMapWeather { MapIndex = Info.Index, Weather = weather });
        }
    }
}