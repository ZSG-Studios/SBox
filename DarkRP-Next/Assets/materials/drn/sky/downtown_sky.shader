import sbox.pass.v1;

[Group( "Climate" )] float4 DrnAir = float4( 1, 0.3, 0, 0 );
[Group( "Climate" )] float4 DrnClock = float4( 12, 0, 0, 0 );
[Group( "Climate" )] float4 DrnLight = float4( 0, 0, 1, 0 );

struct SkyCorner
{
	float3 localPoint : POSITION;
};

struct SkyRay
{
	float4 clip : SV_Position;
	float3 ray : TEXCOORD0;
};

[shader( "vertex" )]
SkyRay MainVs( SkyCorner corner )
{
	SkyRay o;
	o.ray = corner.localPoint;
	o.clip = Position3WsToPs( g_vCameraPositionWs + corner.localPoint * (g_flNearPlane + g_flFarPlane) );
	return o;
}

float SkyHash( float3 p )
{
	p = frac( p * float3( 0.1031, 0.11369, 0.13787 ) );
	p += dot( p, p.yzx + 19.19 );
	return frac( (p.x + p.y) * p.z );
}

float Vapor( float2 p )
{
	float3 cell = float3( floor( p ), 1 );
	float2 f = frac( p );
	f = f * f * (3 - 2 * f);
	float low = lerp( SkyHash( cell ), SkyHash( cell + float3( 1, 0, 0 ) ), f.x );
	float high = lerp( SkyHash( cell + float3( 0, 1, 0 ) ), SkyHash( cell + float3( 1, 1, 0 ) ), f.x );
	return lerp( low, high, f.y );
}

float CloudField( float2 p )
{
	float total = 0;
	float weight = 0.52;
	for ( int i = 0; i < 5; i++ )
	{
		total += weight * Vapor( p );
		p = float2( 1.64 * p.x - 1.22 * p.y, 1.22 * p.x + 1.64 * p.y ) + 7.3;
		weight *= 0.5;
	}
	return total;
}

// A direction-space lattice has neither a longitude seam nor a singularity at the zenith.
float3 Constellations( float3 ray )
{
	float3 p = ray * 78;
	float3 cell = floor( p );
	float roll = SkyHash( cell );
	float3 offset = frac( p ) - 0.5;
	float spread = clamp( length( fwidth( p ) ), 0.055, 0.34 );
	float light = exp2( -4 * dot( offset, offset ) / (spread * spread) );
	float3 tint = lerp( float3( 0.55, 0.76, 1 ), float3( 1, 0.81, 0.64 ), SkyHash( cell + 17 ) );
	return tint * light * smoothstep( 0.75, 1.0, roll ) * (0.013 / (spread * spread));
}

[shader( "pixel" )]
[TwoSided, NoDepthWrite, ShaderFlag( "sky" )]
float4 MainPs( SkyRay inputRay ) : SV_Target0
{
	float3 ray = normalize( inputRay.ray );
	float h = saturate( ray.z );
	float day = saturate( DrnAir.x );
	float rain = saturate( DrnAir.z );
	float fog = saturate( DrnAir.w );
	float cover = saturate( max( DrnAir.y, rain ) );
	float overcast = smoothstep( 0.68, 0.995, cover );
	float angle = DrnClock.x * 0.261799388;
	float2 cycle = float2( cos( angle ), sin( angle ) );
	// Always points to the sun. The shadow caster may switch to the moon at night.
	float3 sunDir = DrnLight.xyz;
	float3 moonDir = -sunDir;
	float facing = saturate( dot( ray, sunDir ) );
	float moonFacing = saturate( dot( ray, moonDir ) );
	float twilight = exp2( -40 * sunDir.z * sunDir.z ) * (1 - rain);
	float3 amber = float3( 1, 0.31, 0.075 );
	float3 horizon = lerp( float3( 0.032, 0.044, 0.078 ), float3( 0.63, 0.78, 0.93 ), day );
	float3 zenith = lerp( float3( 0.002, 0.005, 0.018 ), float3( 0.038, 0.21, 0.53 ), day );
	float3 sky = lerp( horizon, zenith, 1 - exp2( -4.8 * h ) );
	sky += amber * twilight * (0.28 + 1.2 * pow( facing, 6 )) * exp2( -7 * h );
	sky += Constellations( ray ) * (1 - smoothstep( 0, 0.22, day )) * smoothstep( 0.04, 0.33, h );

	// Angular distances stay well conditioned close to the disc centres.
	float sunDistance = length( ray - sunDir );
	float moonDistance = length( ray - moonDir );
	float feather = clamp( length( fwidth( ray ) ) * 0.45, 0.0002, 0.004 );
	float sunDisc = 1 - smoothstep( 0.010 - feather, 0.010 + feather, sunDistance );
	float moonDisc = 1 - smoothstep( 0.013 - feather, 0.013 + feather, moonDistance );
	float above = smoothstep( 0, 0.005, ray.z );
	float sunUp = smoothstep( 0, 0.035, sunDir.z );
	float moonUp = smoothstep( 0, 0.045, moonDir.z );
	float highSun = smoothstep( 0, 0.38, sunDir.z );
	float highMoon = smoothstep( 0, 0.32, moonDir.z );
	float3 solar = lerp( float3( 1, 0.24, 0.045 ), float3( 1, 0.95, 0.83 ), highSun );
	float3 lunar = lerp( float3( 0.78, 0.57, 0.41 ), float3( 0.52, 0.69, 1 ), highMoon );
	float3 sunGlow = solar * sunUp * (0.38 + 0.72 * day);
	float3 moonGlow = lunar * moonUp * (0.028 + 0.048 * highMoon);
	float3 halo = sunGlow * pow( facing, 110 ) + moonGlow * pow( moonFacing, 180 );
	float3 sunlight = solar * sunUp * sunDisc * (1.5 + 6.6 * highSun);
	float3 moonlight = lunar * moonUp * moonDisc * (0.32 + 0.56 * highMoon);
	sky = sky * (1 - above * moonDisc * moonUp) + above * (sunlight + moonlight + halo);

	// Two altitudes drift at different speeds. Both phases meet continuously at midnight.
	float2 plane = ray.xy / (0.12 + h);
	float2 p = plane * 2.25 + cycle * 5.0;
	float vapor = CloudField( p );
	float veil = Vapor( plane * float2( 5, 13 ) + cycle.yx * 8 + DrnClock.y * 0.6 );
	float density = vapor + 0.115 * (veil - 0.5);
	float opacity = smoothstep( 0.76 - cover * 0.61, 0.93 - cover * 0.61, density );
	float relief = saturate( 0.5 + 3 * (vapor - Vapor( p + sunDir.xy * (sunUp - 0.35 * moonUp) * 0.17 )) );
	float3 cloud = lerp( float3( 0.021, 0.029, 0.052 ), float3( 0.79, 0.85, 0.94 ), day );
	cloud *= (0.65 + 0.36 * relief) * (1 - 0.65 * rain);
	cloud += (sunGlow * pow( facing, 10 ) + moonGlow * pow( moonFacing, 10 )) * (1 - opacity) * (1 - rain);
	// A continuous lower deck masks both discs and the blue horizon, even in drizzle.
	float3 deck = cloud * (0.70 + 0.46 * density + 0.10 * veil);
	deck = lerp( deck, deck * 0.68 + horizon * 0.19, exp2( -7 * h ) );
	sky = lerp( sky, cloud, opacity * smoothstep( 0, 0.10, h ) );
	sky = lerp( sky, deck, overcast );
	horizon = lerp( horizon, float3( 0.025, 0.031, 0.043 ) + day * float3( 0.52, 0.55, 0.58 ), overcast );
	float haze = saturate( fog * (0.28 + 0.72 * exp2( -4 * h )) + 0.4 * rain );
	return float4( lerp( sky, horizon * (1 - rain * 0.6), haze ), 1 );
}
