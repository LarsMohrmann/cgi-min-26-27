#version 330 core

// Real brush strokes: every instance is one stroke, a bent strip of triangles.
// Where are the strokes? The surfaces of the world are divided into cells, and every visible cell has one stroke
// at a random place that never changes. So a stroke stays on its wall or car while the camera moves. To find the
// visible cells, a grid of points on the screen looks into the G-buffer. Several points can find the same cell:
// they get exactly the same stroke, and all but one are left out.
layout(location = 0) in vec3 localPosition;     // x = along the stroke, y = across, both -1..1

uniform sampler2D gPosition;
uniform sampler2D gColor;               // alpha 0 = no geometry (sky)
uniform sampler2D uImage;               // simplified by the Kuwahara filter
uniform sampler2D uTensor;              // direction of the brush

uniform vec3 uCameraPosition;
uniform mat4 uViewProjection;
uniform mat4 uInverseViewProjection;
uniform mat4 uPreviousViewProjection;   // of the last frame
uniform vec2 uScreenSize;
uniform float uPixelSize;               // size of a pixel at a distance of 1 meter

uniform bool uCalm;                     // calmer while the camera moves
uniform int uKinds;                     // 3 or 2, see 'kind'
uniform int uGridWidth, uGridHeight;    // number of points on the screen
uniform float uCellSize;                // in pixels
uniform vec2 uStrokeSize;               // half length and half width in pixels
uniform float uMinDetail;               // the stroke is only painted where the image has at least this much detail
uniform float uLayer;                   // 0..1, larger = painted later

// moving objects carry their strokes with them (see painting_noise)
const int MaxObjects = 16;
uniform int uObjectCount;
uniform mat4 uObject[MaxObjects];           // object -> world
uniform mat4 uObjectInverse[MaxObjects];    // world -> object, scaled so that the box reaches from -1 to 1
uniform vec3 uObjectSize[MaxObjects];

flat out vec3 strokeColor;
flat out float strokeSeed;
flat out vec2 strokeSize;       // half length and half width in pixels
out vec2 strokePosition;        // along and across, -1..1

const int Sky = -2, World = -1;     // values of Surface.object
const int FixedToScreen = 2;        // kind of a stroke

struct Surface
{
    vec3 position, normal;      // measured from the object
    int object;                 // number of the moving object, World or Sky
    float pixel;                // how many meters of the surface a pixel covers
};

struct Cell
{
    ivec4 id;                   // two coordinates, the axis the cell looks along, level of the size
    vec3 anchor;                // the place of the stroke, measured from the object
    float size;                 // in meters
};

vec4 random(ivec4 p)
{
    uvec4 q = uvec4(p) * uvec4(1597334673u, 3812015801u, 2798796415u, 1979697957u);
    uint n = (q.x ^ q.y ^ q.z ^ q.w) * 1597334673u;
    n = (n ^ (n >> 15)) * 2246822519u;
    n ^= n >> 13;
    uint m = (n ^ (n >> 16)) * 3266489917u;
    m ^= m >> 15;
    return vec4(n & 65535u, n >> 16, m & 65535u, m >> 16) / 65535.0;
}

vec3 positionAt(vec2 uv) { return textureLod(gPosition, uv, 0.0).xyz; }

// The normal of the G-buffer contains the normal map. Here the real surface is needed: from the neighbors, on
// each axis the nearer one, because the other can already belong to another object.
vec3 flatNormal(vec2 uv, vec3 position)
{
    vec2 texel = 1.0 / uScreenSize;
    vec3 right = positionAt(uv + vec2(texel.x, 0.0)) - position, left = position - positionAt(uv - vec2(texel.x, 0.0));
    vec3 up = positionAt(uv + vec2(0.0, texel.y)) - position, down = position - positionAt(uv - vec2(0.0, texel.y));
    vec3 normal = cross(dot(right, right) < dot(left, left) ? right : left, dot(up, up) < dot(down, down) ? up : down);
    float size = length(normal);
    return size > 0.0 ? normal / size : normalize(uCameraPosition - position);
}

// seen at a flat angle, a pixel covers more of the surface
float pixelOn(vec3 position, vec3 normal)
{
    vec3 toCamera = uCameraPosition - position;
    float distance = length(toCamera);
    return uPixelSize * distance / sqrt(max(abs(dot(normal, toCamera / distance)), 0.06));
}

Surface surfaceAt(vec2 uv)
{
    if (textureLod(gColor, uv, 0.0).a == 0.0)
    {
        // the sky is a sphere around the camera
        vec4 farPoint = vec4(uv * 2.0 - 1.0, 1.0, 1.0) * uInverseViewProjection;
        vec3 direction = normalize(farPoint.xyz / farPoint.w - uCameraPosition);
        return Surface(direction, direction, Sky, uPixelSize);
    }
    vec3 position = positionAt(uv), normal = flatNormal(uv, position);
    float pixel = pixelOn(position, normal);
    for (int i = 0; i < uObjectCount; i++)
    {
        vec3 local = (vec4(position, 1.0) * uObjectInverse[i]).xyz;
        if (all(lessThan(abs(local), vec3(1.0))))
            return Surface(local * uObjectSize[i], normalize((vec4(normal, 0.0) * uObjectInverse[i]).xyz * uObjectSize[i]), i, pixel);
    }
    return Surface(position, normal, World, pixel);
}

// The cells are squares on the plane that fits the surface best: x, y or z. Their size only changes in powers of
// two, so two sizes are drawn at the same time and one grows while the other shrinks ('coarser' = 0 or 1).
Cell cellOf(Surface s, int coarser)
{
    int level = int(floor(log2(s.pixel * uCellSize))) + coarser;
    float size = exp2(float(level));
    vec3 n = abs(s.normal);
    int axis = n.x > n.y && n.x > n.z ? 0 : n.y > n.z ? 1 : 2;
    int a = (axis + 1) % 3, b = (axis + 2) % 3;

    ivec2 square = ivec2(floor(vec2(s.position[a], s.position[b]) / size));
    ivec4 id = ivec4(square, axis + 3 * s.object, level);
    vec2 place = (vec2(square) + random(id).xy) * size;
    // from the found point along the surface to the place of the stroke
    vec3 anchor;
    anchor[a] = place.x;
    anchor[b] = place.y;
    anchor[axis] = s.position[axis] - ((place.x - s.position[a]) * s.normal[a] + (place.y - s.position[b]) * s.normal[b]) / s.normal[axis];
    return Cell(id, anchor, size);
}

// Where the world moves too fast for the eye, strokes on the surfaces would only flicker. There the cells are fixed
// to the screen, and the strokes point in the direction of the movement: along a stroke nobody sees it sliding.
Cell cellOnScreen(vec2 uv)
{
    ivec2 square = ivec2(floor(uv * uScreenSize / uCellSize));
    ivec4 id = ivec4(square, 1000, 0);
    return Cell(id, vec3((vec2(square) + random(id).xy) * uCellSize / uScreenSize, 0.0), 1.0);
}

bool isSame(Cell x, Cell y) { return x.id == y.id && distance(x.anchor, y.anchor) < 0.2 * x.size; }

Cell cellAt(vec2 uv, int kind) { return kind == FixedToScreen ? cellOnScreen(uv) : cellOf(surfaceAt(uv), kind); }

// way of a point on the screen since the last frame, in pixels of an image with 1080 rows
vec2 movementOf(vec3 position, vec2 uv)
{
    vec4 previous = vec4(position, 1.0) * uPreviousViewProjection;
    return (uv - (previous.xy / max(previous.w, 0.01) * 0.5 + 0.5)) * uScreenSize * 1080.0 / uScreenSize.y;
}

vec2 brushDirection(vec2 uv)
{
    vec3 g = textureLod(uTensor, uv, 0.0).xyz;
    float across = 0.5 * atan(2.0 * g.y, g.x - g.z);
    return vec2(-sin(across), cos(across));
}

void main()
{
    // outside of the screen: nothing is drawn. Every 'return' before the end leaves the stroke out.
    gl_Position = vec4(2.0, 2.0, 2.0, 1.0);
    strokeColor = vec3(0.0);
    strokeSeed = 0.0;
    strokeSize = uStrokeSize;
    strokePosition = localPosition.xy;

    // three strokes for every point of the grid: 0 = cells of the fitting size, 1 = twice as large, 2 = on the screen
    int kind = gl_InstanceID % uKinds, index = gl_InstanceID / uKinds;
    vec2 toNext = 1.0 / vec2(uGridWidth, uGridHeight);
    vec2 point = (vec2(index % uGridWidth, index / uGridWidth) + 0.5) * toNext;
    Cell cell = cellAt(point, kind);
    if (isSame(cell, cellAt(point - vec2(toNext.x, 0.0), kind))) return;
    if (isSame(cell, cellAt(point - vec2(0.0, toNext.y), kind))) return;

    // the place of the stroke in the world and on the screen
    Surface surface = surfaceAt(point);
    vec3 anchor = cell.anchor, normal = surface.normal;
    vec2 start = anchor.xy;
    if (kind != FixedToScreen)
    {
        if (surface.object == Sky) anchor = uCameraPosition + normalize(anchor) * 1000.0;
        else if (surface.object >= 0)
        {
            anchor = (vec4(anchor / uObjectSize[surface.object], 1.0) * uObject[surface.object]).xyz;
            normal = normalize((vec4(normal / uObjectSize[surface.object], 0.0) * uObject[surface.object]).xyz);
        }
        vec4 projected = vec4(anchor, 1.0) * uViewProjection;
        if (projected.w <= 0.01) return;
        start = projected.xy / projected.w * 0.5 + 0.5;

        // On uneven ground, the points that can find this cell calculate a slightly different height for the stroke,
        // and it would jump whenever another point finds it first. So ask the surface at the place of the stroke.
        if (uCalm && surface.object == World && start == clamp(start, 0.0, 1.0) && textureLod(gColor, start, 0.0).a > 0.0)
        {
            int axis = cell.id.z - 3 * World;
            vec3 ground = positionAt(start), n = flatNormal(start, ground);
            if (distance(ground, anchor) < 0.5 * cell.size && abs(n[axis]) > 0.3)
            {
                vec3 offset = anchor - ground;
                offset[axis] = 0.0;
                anchor[axis] = ground[axis] - dot(offset, n) / n[axis];
                normal = n;
                projected = vec4(anchor, 1.0) * uViewProjection;
                if (projected.w <= 0.01) return;
                start = projected.xy / projected.w * 0.5 + 0.5;
            }
        }
    }
    // strokes a little outside of the screen reach into it; there the image and the G-buffer end, so ask at the border
    vec2 visible = clamp(start, 0.5 / uScreenSize, 1.0 - 0.5 / uScreenSize);
    vec2 outside = abs(start - visible) * uScreenSize;
    if (max(outside.x, outside.y) > uCellSize * 2.0) return;
    bool isSky = textureLod(gColor, visible, 0.0).a == 0.0;

    float strength = 1.0;
    vec2 direction = brushDirection(visible);
    vec2 size = uStrokeSize;
    if (kind == FixedToScreen)
    {
        Surface below = surfaceAt(visible);
        if (below.object != World) return;
        vec2 movement = movementOf(below.position, visible);
        strength = smoothstep(12.0, 30.0, length(movement));
        if (strength == 0.0) return;
        direction = normalize(movement);
        size.x *= 1.6;
    }
    else
    {
        // Is the place visible? If something else is there, the stroke shrinks.
        if (isSky != (surface.object == Sky)) return;
        if (!isSky && start == visible) strength = 1.0 - smoothstep(0.4, 1.0, distance(positionAt(start), anchor) / cell.size);
        // the wrong size for this distance: the other one of the two sizes takes over
        float pixel = isSky ? uPixelSize : pixelOn(anchor, normal);
        strength *= smoothstep(0.0, 0.6, 1.0 - abs(log2(pixel * uCellSize) - float(cell.id.w)));
        // too fast: the strokes on the screen take over (they are already there when these begin to shrink)
        if (surface.object == World) strength *= 1.0 - smoothstep(25.0, 50.0, length(movementOf(anchor, start)));
    }

    // fine strokes only where there is something to see
    vec3 tensor = textureLod(uTensor, visible, 0.0).xyz;
    strength *= smoothstep(uMinDetail * 0.5, uMinDetail * 1.5 + 1e-6, sqrt(tensor.x + tensor.z) + 1e-5);
    if (strength < 0.15) return;

    vec4 chance = random(cell.id + ivec4(0, 0, 0, 77));
    size *= strength * (0.7 + 0.6 * chance.xy);
    vec3 color = textureLod(uImage, visible, 0.0).rgb;

    // The brush follows the direction of the image. It is lifted when the color below is no longer its own.
    const int Steps = 5;
    vec2 path[Steps + 1], directions[Steps + 1];
    path[0] = start;
    directions[0] = direction;
    float side = localPosition.x < 0.0 ? -1.0 : 1.0;
    direction *= side;
    float reach = 0.0;
    bool isPainting = true;
    // in dark places smaller differences count
    float gain = clamp(0.5 / (max(color.r, max(color.g, color.b)) + 0.02), 1.0, 4.0);
    vec3 origin = positionAt(visible), flatOrigin = flatNormal(visible, origin);
    float originDistance = distance(origin, uCameraPosition);
    for (int i = 1; i <= Steps; i++)
    {
        path[i] = path[i - 1] + direction * size.x / float(Steps) / uScreenSize;
        vec2 next = kind == FixedToScreen ? direction : brushDirection(path[i]);
        if (dot(next, direction) < 0.0) next = -next;      // the tensor knows no forwards and backwards
        direction = normalize(mix(direction, next, 0.7));
        directions[i] = direction * side;
        float difference = distance(textureLod(uImage, path[i], 0.0).rgb, color) * gain;
        float match = 1.0 - smoothstep(0.08, 0.22, difference);
        // Something else begins here, e.g. the forest behind a wall: it is clearly nearer or further away and not on the same plane
        // (the ground also becomes further away, but stays one plane).
        if (!isSky && textureLod(gColor, path[i], 0.0).a > 0.0)
        {
            vec3 there = positionAt(path[i]);
            float ratio = distance(there, uCameraPosition) / originDistance;
            if (max(ratio, 1.0 / ratio) > 1.15 && abs(dot(there - origin, flatOrigin)) > 0.04 * originDistance) match = 0.0;
        }
        if (isPainting) reach += match;
        isPainting = isPainting && match > 0.5;
    }
    reach = max(reach, 0.6);

    // the point of the strip on this path
    float along = abs(localPosition.x) * reach;
    int before = min(int(along), Steps - 1);
    vec2 center = mix(path[before], path[before + 1], along - float(before));
    vec2 forward = normalize(mix(directions[before], directions[before + 1], along - float(before)));
    vec2 screen = center + vec2(-forward.y, forward.x) * localPosition.y * size.y / uScreenSize;

    // every stroke is mixed a little differently: brighter or darker, warmer or colder
    color *= 1.0 + (chance.z - 0.5) * 0.22 + vec3(0.12, 0.0, -0.10) * (chance.w - 0.5);
    float gray = dot(color, vec3(0.299, 0.587, 0.114));
    strokeColor = clamp(mix(vec3(gray), color, 1.2), 0.0, 1.0);
    strokeSeed = chance.x * 200.0;
    strokeSize = size;
    // the depth is the order of painting: first the layer, then a random number that never changes
    gl_Position = vec4(screen * 2.0 - 1.0, -uLayer - 0.3 * random(cell.id).z, 1.0);
}
