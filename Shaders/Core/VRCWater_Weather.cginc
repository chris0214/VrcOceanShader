#ifndef VRCWATER_WEATHER_INCLUDED
#define VRCWATER_WEATHER_INCLUDED

// Global-only uniforms. Declaring these in Properties would hide the Udon values.
float4 _UdonVRCRain_Params, _UdonVRCRain_Wind;
float4 _UdonVRCSnow_Params, _UdonVRCSnow_Wind;
float _LinkVRCWeather, _WeatherRainStrength, _WeatherWindStrength;

// Unresolved drop impacts broaden the reflection lobe above water. Keep the
// geometric waves, buoyancy, refraction and underwater pass unchanged.
float VRCWater_RainRoughness()
{
    float impact = (_LinkVRCWeather > 0.5 && _UdonVRCRain_Params.w > 0.5)
        ? saturate(_UdonVRCRain_Params.x * _WeatherRainStrength) : 0.0;
    return 0.055 * impact;
}

// One expanding ring per cell. Keep the center jitter plus the outer edge below
// half a cell so a drop can never be clipped at the cell boundary.
float2 VRCWater_DropSlope(float2 p, float t, float rain)
{
    float2 cell = floor(p);
    float3 seed = frac(cell.xyx * float3(0.1031, 0.1030, 0.0973));
    seed += dot(seed, seed.yzx + 33.33);
    float3 rnd = frac((seed.xxy + seed.yzz) * seed.zyx);
    float cycle = t + rnd.z;
    float age = frac(cycle);
    float2 offset = frac(p) - 0.5 - (frac(rnd.xy + floor(cycle) * float2(0.382, 0.618)) - 0.5) * 0.24;
    float radius = max(length(offset), 0.0001);
    float x = (radius - (0.025 + age * 0.285)) / 0.065;
    float band = saturate(1.0 - x * x);
    float amplitude = x * band * band * (1.0 - age) * smoothstep(0.0, 0.08, age);
    float density = saturate((rain - frac(rnd.x + floor(cycle) * 0.7549)) * 8.0 + 0.5);
    return (offset / radius) * (amplitude * density);
}

float2 VRCWater_ActiveWeatherSlope(float2 xz, float time, float distanceToEye, bool hasRain, bool hasSnow)
{
    float rain = hasRain ? saturate(_UdonVRCRain_Params.x) : 0.0;
    float2 slope = 0.0;
    UNITY_BRANCH
    if (rain > 0.0 && _WeatherRainStrength > 0.0 && distanceToEye < 14.0)
    {
        float2 p = xz * 2.7;
        float2 rings = VRCWater_DropSlope(p, time * 1.85, rain);
        rings += VRCWater_DropSlope(p * 1.31 + 0.47, time * 2.23, rain);
        slope = rings * (0.36 * sqrt(rain) * _WeatherRainStrength * (1.0 - smoothstep(4.0, 14.0, distanceToEye)));
    }

    // Snow wind.w is turbulence, rain wind.w is speed. Use world XZ in both cases.
    float snow = hasSnow ? saturate(_UdonVRCSnow_Params.x) : 0.0;
    float snowWeight = !hasRain ? 1.0 : snow / max(rain + snow, 0.001);
    float2 wind = lerp(_UdonVRCRain_Wind.xz, _UdonVRCSnow_Wind.xz, snowWeight);
    float speed = length(wind);
    UNITY_BRANCH
    if (speed > 0.01 && _WeatherWindStrength > 0.0)
    {
        float2 dir = wind / speed;
        float2 crossDir = float2(-dir.y, dir.x);
        float u = dot(xz, dir);
        float v = dot(xz, crossDir);
        float wave = sin(23.0 * u + 4.0 * v - 9.0 * time) + 0.55 * sin(37.0 * u - 8.0 * v - 12.0 * time);
        slope += dir * (0.032 * _WeatherWindStrength * saturate(speed / 6.0)
            * (1.0 - smoothstep(7.0, 24.0, distanceToEye)) * wave);
    }
    return slope;
}

float2 VRCWater_WeatherSlope(float2 xz, float time, float distanceToEye)
{
    bool hasRain = _UdonVRCRain_Params.w > 0.5;
    bool hasSnow = _UdonVRCSnow_Params.w > 0.5;
    float2 slope = 0.0;
    UNITY_BRANCH
    if (_LinkVRCWeather >= 0.5 && distanceToEye < 24.0 && (hasRain || hasSnow))
        slope = VRCWater_ActiveWeatherSlope(xz, time, distanceToEye, hasRain, hasSnow);
    return slope;
}
#endif
