#version 330 core

// Step 1: the panorama (equirectangular: longitude = x, latitude = y) is copied into a cube map.
uniform sampler2D uPanorama;
uniform int uFace;

in vec2 uv;
out vec4 outColor;

const float PI = 3.14159265359;

// The direction from the center of the cube through the pixel uv (0..1) of cube map side face
// (0 = +X, 1 = -X, 2 = +Y, 3 = -Y, 4 = +Z, 5 = -Z), as OpenGL defines the sides.
vec3 cubeDirection(int face, vec2 uv)
{
    vec2 st = uv * 2.0 - 1.0;
    vec3 direction;
    if (face == 0)      direction = vec3( 1.0, -st.y, -st.x);
    else if (face == 1) direction = vec3(-1.0, -st.y,  st.x);
    else if (face == 2) direction = vec3( st.x,  1.0,  st.y);
    else if (face == 3) direction = vec3( st.x, -1.0, -st.y);
    else if (face == 4) direction = vec3( st.x, -st.y,  1.0);
    else                direction = vec3(-st.x, -st.y, -1.0);
    return normalize(direction);
}

void main()
{
    vec3 d = cubeDirection(uFace, uv);

    // direction -> longitude and latitude -> texture coordinate of the panorama
    vec2 panoramaUv = vec2(atan(d.z, d.x) / (2.0 * PI) + 0.5, asin(clamp(d.y, -1.0, 1.0)) / PI + 0.5);
    outColor = vec4(texture(uPanorama, panoramaUv).rgb, 1.0);
}
