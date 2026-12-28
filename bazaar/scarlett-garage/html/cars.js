// Scarlett Garage (Apache-2.0). A side view for each kind of car of config.lua, drawn for this resource: none of the game goes in it.
// Each one is a list of SVG paths, in a box of 240 x 80 with the ground at the bottom.
'use strict';

const wheel = (x, y, r) => `M${x - r} ${y}a${r} ${r} 0 1 0 ${2 * r} 0a${r} ${r} 0 1 0 ${-2 * r} 0zM${x - r * .55} ${y}a${r * .55} ${r * .55} 0 1 1 ${r * 1.1} 0a${r * .55} ${r * .55} 0 1 1 ${-r * 1.1} 0z`;
const ring = (x, y, r) => `M${x - r} ${y}a${r} ${r} 0 1 0 ${2 * r} 0a${r} ${r} 0 1 0 ${-2 * r} 0zM${x - r * .88} ${y}a${r * .88} ${r * .88} 0 1 1 ${r * 1.76} 0a${r * .88} ${r * .88} 0 1 1 ${-r * 1.76} 0z`;

const SHAPES = {
  bicycle: [ring(86, 58, 22), ring(156, 58, 22), 'M85 59l15-29h-8v-4h20v4h-7l-3 6h40l-3-9h-8v-4h11l15 34-4 2-8-18-24 24H89zM99 41l-8 16h25zM105 41l14 14 21-14z'],
  motorbike: [wheel(68, 58, 22), wheel(176, 58, 22), 'M46 32l34 3 18-6h26l16-10-6-7h12l8 8 18 36-4 3-14-22-12 10 4 14-14 10h-26l-10-12-24 2-4-3 22-13-8-9-32-1z'],
  sedan: [wheel(62, 64, 15), wheel(182, 64, 15), 'M16 60l2-20 28-5 24-18q4-3 10-3h50q6 0 11 3l27 18 38 6q10 2 12 10l2 11-20 4a20 20 0 0 0-39-2H82a20 20 0 0 0-39 1zM60 34h42V20H84q-4 0-7 2zM108 34h50l-19-12q-3-2-7-2h-24z'],
  muscle: [wheel(58, 63, 16), wheel(184, 63, 16), 'M12 58l2-22 34-3 30-15q4-2 9-2h36q6 0 11 3l22 14 58 4q10 1 11 9l2 14-20 5a21 21 0 0 0-41-3H79a21 21 0 0 0-41 1zM76 33h34V21H92q-4 0-7 2zM116 33h28l-14-10q-3-2-7-2h-7z'],
  offroad: [wheel(58, 60, 20), wheel(184, 60, 20), 'M14 50V28h62V9q0-3 4-3h54q4 0 7 3l15 18 60 4q8 1 9 8l1 14-16 1a26 26 0 0 0-51 0H83a26 26 0 0 0-50 0zM84 28h26V13H84zM116 28h30l-11-13q-2-2-5-2h-14z'],
  sports: [wheel(56, 64, 16), wheel(186, 64, 16), 'M10 60l3-18-3-8h20l40-11q24-7 50 1l40 14 44 8q14 3 17 13l1 6-15 2a21 21 0 0 0-41-3H77a21 21 0 0 0-41-1zM74 36h38V25q-20-2-38 11zM118 36h24l-13-6q-5-2-11-2.5z'],
};
