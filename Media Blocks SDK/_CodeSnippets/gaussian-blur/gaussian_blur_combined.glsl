#version 100
#ifdef GL_ES
precision mediump float;
#endif

// Receive texture coordinates from vertex shader
varying vec2 v_texcoord;

// The texture sampler
uniform sampler2D tex;

// Blur parameters
uniform float blur_radius;  // Distance between the samples in pixels (0.0 to 10.0)
uniform float tex_width;    // Texture width
uniform float tex_height;   // Texture height

// Gaussian sigma in samples, matches the two-pass standard kernel
#define SIGMA 1.8

void main() {
    // 9x9 Gaussian kernel in one pass: simpler than two passes, but 81 texture reads per pixel instead of 18
    vec2 texelSize = vec2(1.0 / tex_width, 1.0 / tex_height);
    vec3 result = vec3(0.0);
    float weightSum = 0.0;

    for (int y = -4; y <= 4; y++) {
        for (int x = -4; x <= 4; x++) {
            vec2 tap = vec2(float(x), float(y));
            float weight = exp(-dot(tap, tap) / (2.0 * SIGMA * SIGMA));
            result += texture2D(tex, v_texcoord + tap * blur_radius * texelSize).rgb * weight;
            weightSum += weight;
        }
    }

    gl_FragColor = vec4(result / weightSum, 1.0);
}
