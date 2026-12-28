"use strict";
// Set the mask in the real server process, inherited by native generator children.
// No shell or child supervisor; retain the existing Node lifecycle and signals.
process.umask(0o077);
require("./bundle.js");
