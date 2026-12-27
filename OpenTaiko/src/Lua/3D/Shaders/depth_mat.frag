#version 300 es
precision highp float;
in vec2 vUV;
uniform sampler2D uTex; uniform vec2 uCut;      // opacity, cutoff
#ifdef IMPOSTOR
#define CARD_DEPTH
//#impostor
void main(){ readCard(); if (gCard.a * uCut.x < uCut.y) discard; }
#else
void main(){ if (texture(uTex, vUV).a * uCut.x < uCut.y) discard; }
#endif
