// The same in the other language, and it asks the Lua one for something.
const times = GetResourceKvpInt('times') + 1;
SetResourceKvpInt('times', times);
console.log(`smoke-js times=${times} double=${exports['smoke-lua'].double(21)}`);
