#version 300 es
precision highp float;
in float vCamZ; in vec3 vWorld; in vec3 vNormal;
uniform vec3 uCam, uF;
uniform vec2 uW;
//#prepass
void main(){
    vec3 eye = uW.x > 0.5 ? uCam - vWorld : -uF;
    prepassOut(normalize(dot(vNormal, eye) < 0.0 ? -vNormal : vNormal), 1.0, vCamZ);
}
