//Stylized Grass Shader
//Staggart Creations (http://staggart.xyz)
//Copyright protected under Unity Asset Store EULA

//Properties
TEXTURE2D(_WindMap); SAMPLER(sampler_WindMap);
float4 _GlobalWindParams;
//X: Bounded periodic flutter phase [0, 16)
//Y: Strength multiplier
//Z: Gust multiplier
//W: 1 if PsxPineWindController active
float _WindStrength;
float4 _GlobalWindDirection;
//XY: Stable wave propagation axis (XZ), Z: Macro weather gust swell (0..1), W: Live wind speed (0..6)
float4 _GlobalWindGust;
//XYZ: Bounded [0..2PI) phases for 3 overlapping meadow wind waves, W: Overall foliage wind intensity
float4 _GlobalWindWaves;

// Period-1 smooth wave in [-1, 1] — seamless when phase wraps at any integer (zero float precision jitter!)
float2 GrassSmoothOsc(float2 x)
{
	float2 tri = abs(frac(x + 0.5) * 2.0 - 1.0);
	return (tri * tri * (3.0 - 2.0 * tri) - 0.5) * 2.0;
}

struct WindSettings
{
	float mask;
	float ambientStrength;
	float speed;
	float time;
	float3 direction;
	float swinging;

	float randObject;
	float randVertex;
	float randObjectStrength;

	float3 gustDirection;

	float gustStrength;
	float gustFrequency;
};

WindSettings PopulateWindSettings(in float strength, float speed, float4 direction, float swinging, float mask, float randObject, float randVertex, float randObjectStrength, float gustStrength, float gustFrequency)
{
	WindSettings s = (WindSettings)0;

	//Apply WindZone / PsxPineWindController strength
	if (_GlobalWindParams.w > 0.5)
	{
		strength *= _GlobalWindParams.y;
		gustStrength *= _GlobalWindParams.z;

		direction.xyz = _GlobalWindDirection.xyz;
		s.gustDirection = _GlobalWindDirection.xyz;
		s.time = _GlobalWindParams.x;
	}
	else if (_GlobalWindParams.x > 0)
	{
		strength *= _GlobalWindParams.y;
		gustStrength *= _GlobalWindParams.z;

		direction.xyz = _GlobalWindDirection.xyz;
		s.gustDirection = _GlobalWindDirection.xyz;
		s.time = _GlobalWindParams.x;
	}
	else
	{
		s.gustDirection = direction.xyz;
		s.time = _TimeParameters.x;
	}

	s.ambientStrength = strength;
	s.speed = speed;
	s.direction.xyz = direction.xyz;
	s.swinging = swinging;
	s.mask = mask;
	s.randObject = randObject;
	s.randVertex = randVertex;
	s.randObjectStrength = randObjectStrength;
	s.gustStrength = gustStrength;
	s.gustFrequency = gustFrequency;

	return s;
}

//World-align UV moving in wind direction
float2 GetGustingUV(float3 positionWS, in float speed, in float freq, in float3 dir)
{
	if (_GlobalWindParams.w > 0.5)
	{
		// Use rotation-proof integrated XZ scroll so rotating wind direction NEVER accelerates UV scrolling over time!
		float worldFreq = clamp(freq, 1.5, 5.0) * 0.011;
		return (positionWS.xz * worldFreq) - (_GlobalWindGust.xy * clamp(freq, 1.5, 5.0) * 0.35);
	}
	return (positionWS.xz * freq * 0.01) - (speed * freq * 0.01) * dir.xz;
}

//World-align UV moving in wind direction
float2 GetGustingUV(float3 positionWS, WindSettings s)
{
	return GetGustingUV(positionWS, s.time * s.speed, s.gustFrequency, s.gustDirection);
}

#if defined(SHADER_STAGE_VERTEX) || defined(SHADER_STAGE_DOMAIN)
#define SAMPLE_GUST_MAP(texName, sampler, uv) SAMPLE_TEXTURE2D_LOD(texName, sampler, uv, 0)
#else
#define SAMPLE_GUST_MAP(texName, sampler, uv) SAMPLE_TEXTURE2D(texName, sampler, uv)
#endif

float SampleGustMap(float3 positionWS, WindSettings s)
{
	if (_GlobalWindParams.w > 0.5)
	{
		float2 waveDir1 = dot(_GlobalWindGust.xy, _GlobalWindGust.xy) > 0.0001
			? normalize(_GlobalWindGust.xy)
			: normalize(s.direction.xz + float2(0.0001, 0.0));
		float2 waveDir2 = float2(waveDir1.x * 0.829038 - waveDir1.y * 0.559193, waveDir1.x * 0.559193 + waveDir1.y * 0.829038);
		float w1 = 0.5 + 0.5 * sin(dot(positionWS.xz, waveDir1) * 0.42 - _GlobalWindWaves.x);
		float w2 = 0.5 + 0.5 * sin(dot(positionWS.xz, waveDir2) * 0.66 - _GlobalWindWaves.y);
		float rollingGust = (w1 * w1) * 0.62 + (w2 * w2) * 0.38;
		return rollingGust * s.gustStrength * s.mask;
	}

	float2 gustUV = GetGustingUV(positionWS, s);

	float gust = SAMPLE_GUST_MAP(_WindMap, sampler_WindMap, gustUV).r;

	gust *= s.gustStrength * s.mask;

	return gust;
}

float4 GetWindOffset(in float3 positionOS, in float3 positionWS, float rand, WindSettings s)
{
	float4 offset = 0;

#if !defined(DISABLE_WIND)
	// Uniform early-out for static foliage materials
	if (s.ambientStrength <= 0.001 && s.gustStrength <= 0.001) return 0;

	if (_GlobalWindParams.w > 0.5)
	{
		// Pure-ALU 3-wave rolling meadow gust animator (identical to LELDOOM_PSXGrass.shader!):
		// 1. Sustained downwind lean (never snaps upright every 1s).
		// 2. Broad ~15m primary wave + diagonal ~9.5m intersecting wave create organic sweeping gust pockets that hold 2-4s.
		// 3. Fine ~3.8m cross-wind blade ripple + subtle 3D cross-wind weave (zero texture fetches, zero time-drift forever!).
		float matScale = saturate(max(s.ambientStrength, 0.25) * 1.35);
		float objVariation = lerp(0.84, 1.16, rand * saturate(s.randObjectStrength + 0.35));
		float windIntensity = _GlobalWindWaves.w * matScale * objVariation;
		if (windIntensity <= 0.001) return 0;

		float macroGust = saturate(_GlobalWindGust.z);
		float2 bendDir = dot(s.direction.xz, s.direction.xz) > 0.0001 ? normalize(s.direction.xz) : float2(0.0, 1.0);
		float2 waveDir1 = dot(_GlobalWindGust.xy, _GlobalWindGust.xy) > 0.0001 ? normalize(_GlobalWindGust.xy) : bendDir;

		// Wave 2 rotated +34 deg, Wave 3 rotated -28 deg for natural non-repeating interference patterns
		float2 waveDir2 = float2(waveDir1.x * 0.829038 - waveDir1.y * 0.559193, waveDir1.x * 0.559193 + waveDir1.y * 0.829038);
		float2 waveDir3 = float2(waveDir1.x * 0.882948 + waveDir1.y * 0.469472, -waveDir1.x * 0.469472 + waveDir1.y * 0.882948);

		float tuftSeed = frac(positionWS.x * 0.173 + positionWS.z * 0.291 + rand * 1.37);
		float vtxOffset = length(positionOS.xz) * s.randVertex * 0.25;

		float w1Raw = 0.5 + 0.5 * sin(dot(positionWS.xz, waveDir1) * 0.42 - _GlobalWindWaves.x);
		float w2Raw = 0.5 + 0.5 * sin(dot(positionWS.xz, waveDir2) * 0.66 - _GlobalWindWaves.y);
		float w3Raw = sin(dot(positionWS.xz, waveDir3) * 1.65 - _GlobalWindWaves.z + (tuftSeed + vtxOffset) * 6.283185);

		float rollingGust = (w1Raw * w1Raw) * 0.62 + (w2Raw * w2Raw) * 0.38;

		float steadyLean = windIntensity * (0.14 + 0.08 * macroGust);
		float gustWavePush = windIntensity * (0.34 + 0.20 * macroGust) * rollingGust;
		float bladeFlutter = w3Raw * windIntensity * (0.065 + 0.035 * rollingGust);

		float downwind = max(0.0, steadyLean + gustWavePush + bladeFlutter);
		float2 crossDir = float2(-bendDir.y, bendDir.x);
		float crossWeave = ((w2Raw - 0.5) * 0.14 + w3Raw * 0.045) * windIntensity;

		float tipWeight = s.mask * (0.45 + 0.55 * s.mask);
		float2 horiz = (bendDir * downwind + crossDir * crossWeave) * tipWeight;

		float maxBend = 0.72 * max(s.mask, 0.001);
		float hLen = length(horiz);
		if (hLen > 0.0001)
		{
			float clampedLen = maxBend * (hLen / (hLen + maxBend * 0.55));
			horiz *= (clampedLen / hLen);
			hLen = clampedLen;
		}

		offset.xz = horiz;
		offset.y = hLen * hLen * 0.68;
		offset.a = saturate(hLen * 1.5);
	}
	else
	{
		// Fallback when inspecting prefab outside a scene with PsxPineWindController
		float f = length(positionOS.xz) * s.randVertex;
		float strength = s.ambientStrength * 0.5 * lerp(1, rand, s.randObjectStrength);
		float2 sine = sin(s.speed * (s.time + (rand * s.randObject) + f));
		sine = lerp(sine * 0.5 + 0.5, sine, s.swinging);

		float2 gust = 0;
		if (s.gustStrength > 0.001)
			gust = SampleGustMap(positionWS, s).xx;

		sine = sine * s.mask * strength;
		offset.xz = (sine + gust) * s.direction.xz;
		offset.y = s.mask;

		float windWeight = length(offset.xz) + 0.0001;
		windWeight = pow(windWeight, 1.5);
		offset.y *= windWeight;
		offset.a = windWeight;
	}
#endif

	return offset;
}

void GetWindOffset_float(in float3 positionOS, in float3 positionWS, float rand, in float strength, float speed, float3 direction, float swinging, float mask, float randObject, float randVertex, float randObjectStrength, float gustStrength, float gustFrequency, out float3 offset)
{
	WindSettings s = PopulateWindSettings(strength, speed, direction.xyzz, swinging, mask, randObject, randVertex, randObjectStrength, gustStrength, gustFrequency);

	offset = GetWindOffset(positionOS, positionWS, rand, s).xyz;

	//Negate component so the entire vector can just be additively applied
	offset.y = -offset.y;
}