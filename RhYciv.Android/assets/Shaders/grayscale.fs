#version 330

// Input vertex attributes (from vertex shader)
in vec2 fragTexCoord;
in vec4 fragColor;

// Input uniform values
uniform sampler2D texture0;
uniform vec4 colDiffuse;

// Output fragment color
out vec4 finalColor;

// NOTE: Add here your custom variables

void main()
{
    // Texel color fetching from texture sampler
    vec4 texelColor = texture(texture0, fragTexCoord)*colDiffuse*fragColor;

    // Convert texel color to grayscale using NTSC conversion weights
    float gray = dot(texelColor.rgb, vec3(0.299, 0.587, 0.114));

    // Calculate final fragment color. The flat fill that used to sit here drew
    // every sleeping unit as one undifferentiated grey blob, which read as a
    // missing sprite rather than an asleep one; the real luminance keeps the
    // unit recognizable while still reading as grey.
    finalColor = vec4(gray, gray, gray, texelColor.a);
}