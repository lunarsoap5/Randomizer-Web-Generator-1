"use strict";
const fs = require("node:fs");
const assert = require("node:assert/strict");
const crypto = require("node:crypto");
const cp = require("node:child_process");

assert.equal(process.getuid(), 10001);
assert.equal(process.getgid(), 10001);
assert.equal(process.versions.node.split(".")[0], "26");
assert.ok(!process.env.LD_LIBRARY_PATH, "Unexpected LD_LIBRARY_PATH override");
for (const path of [
    "/bin/sh", "/bin/bash", "/bin/dash", "/bin/busybox",
    "/usr/bin/sh", "/usr/bin/bash", "/usr/bin/dash", "/usr/bin/busybox",
    "/usr/bin/apt", "/usr/bin/apt-get", "/usr/bin/dpkg", "/usr/bin/perl",
    "/usr/bin/curl", "/usr/bin/wget", "/usr/bin/gcc", "/usr/local/bin/npm"
]) {
    try { fs.lstatSync(path); throw Error("Unexpected tool: " + path); }
    catch (e) { if (e.code !== "ENOENT") throw e; }
}
const data = fs.statSync("/data");
assert.equal(data.uid, 10001); assert.equal(data.gid, 10001);
assert.equal(data.mode & 0o777, 0o700);
const multiarch = {x64:"x86_64-linux-gnu", arm64:"aarch64-linux-gnu"}[process.arch];
assert.ok(multiarch, "Unsupported native architecture");
const lib = "/usr/lib/" + multiarch + "/libatomic.so.1";
const stat = fs.statSync(lib);
assert.equal(stat.uid, 0);
assert.equal(stat.gid, 0);
assert.equal(stat.mode & 0o777, 0o444);
for (const dir of ["/usr/lib", "/usr/lib/" + multiarch]) {
    const d = fs.statSync(dir);
    assert.equal(d.uid, 0);
    assert.equal(d.mode & 0o022, 0, "System library directory writable by group/other");
}
const origin = fs.readFileSync("/usr/share/tprgen/node-runtime-origin.txt", "utf8");
const lines = origin.trim().split("\n");
assert.match(lines[0], /^libatomic1(?:\s|:)/);
for (const [original, installed] of [["/usr/local/bin/node","/usr/local/bin/node"],["/node-runtime/libatomic.so.1",lib]]) {
    const hashLine = lines.find(l => l.endsWith("  " + original));
    assert.ok(hashLine, "Missing binary fingerprint");
    assert.equal(crypto.createHash("sha256").update(fs.readFileSync(installed)).digest("hex"), hashLine.split(/\s+/)[0]);
}
const loaded = process.report.getReport().sharedObjects.filter(p => p.endsWith("/libatomic.so.1"));
assert.equal(loaded.length, 1, "Expected exactly one loaded libatomic.so.1");
assert.equal(fs.realpathSync(loaded[0]), fs.realpathSync(lib), "Unexpected libatomic loader path");
const tfm = JSON.parse(fs.readFileSync("/app/generator/TPRandomizer.runtimeconfig.json","utf8"));
assert.equal(tfm.runtimeOptions.tfm,"net10.0");
const dotnet = "/usr/share/dotnet/dotnet";
assert.match(cp.execFileSync(dotnet, ["--list-runtimes"], {encoding:"utf8"}), /^Microsoft\.NETCore\.App 10\./m);
fs.accessSync("/app/generator/TPRandomizer", fs.constants.X_OK);
assert.equal(fs.statSync("/usr/app/.env").size, 0);
assert.equal(fs.statSync("/env_config").size, 0);
assert.ok(new Intl.DateTimeFormat("fr-FR", {timeZone:"America/Chicago"}).format(new Date("2024-07-01T12:00:00Z")));
if (process.argv.includes("--build")) {
    cp.execFileSync(dotnet, ["/opt/tprgen/probe/Probe.dll"], {stdio:"inherit"});
} else {
    assert.ok(!fs.existsSync("/opt/tprgen/probe/Probe.dll"), "Build-time probe leaked into runtime");
}
console.log("PASS: shell/tool absence, UID, data mode, Node/library fingerprints and native runtime");
