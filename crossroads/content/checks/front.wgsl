// Green where a thing faces the camera and red where it faces away, by where this shader thinks the camera is.
// material.parameters[0]: xyz the middle of the thing, w 1, or -1 to look the wrong way on purpose.
//
// The Engine turns a normal toward where it thinks the camera is, so that alone would always look right. It also has to
// point out of the thing.

#import rusty::types::Surface
#import rusty::material::material
#import rusty::view::frame

fn shade(surface: Surface) -> vec4<f32> {
    let middle = material.parameters[0];
    let camera = (frame.camera.xyz - surface.world_position) * middle.w;
    let front = dot(surface.normal, camera) > 0.0 && dot(surface.normal, surface.world_position - middle.xyz) > 0.0;
    return select(vec4<f32>(1.0, 0.0, 0.0, 1.0), vec4<f32>(0.0, 1.0, 0.0, 1.0), front);
}
