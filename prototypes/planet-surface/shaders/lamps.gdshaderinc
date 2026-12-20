// How much of a lamp's light a surface turned from it still gets, as the walls about it would send back. Indoors the sky gives
// nothing, so without it a face turned from every lamp in a lit room is pure black. Lamps' alone: the sun's shade has the sky's
// light, and where no lamp reaches nothing is added.
const float LAMP_BOUNCE = 0.05;
