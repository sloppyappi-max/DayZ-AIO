Code by others that the Real-world map page's detailed globe uses (js/streetmap.js loads it only when the globe is shown).

MapLibre GL JS 6.22.0, https://maplibre.org (the npm package maplibre-gl), BSD 3-Clause licence: LICENSE-maplibre-gl.txt.
The files are the package's, unchanged, except that the last line of the two scripts (a link to their source maps,
which aren't included) is left out. tests/smoke.js checks that they are still these:

  js/vendor/maplibre-gl.js           from dist/maplibre-gl.mjs          sha256 086e08d2757b209173536a7330a36b54489faa3bdfbfb2ddaa2fbc3dc77f1931
  js/vendor/maplibre-gl-worker.js    from dist/maplibre-gl-worker.mjs   sha256 eadb2839d78d0a00fa401e7442f870a64af9a51155d2e269881b8e6312229b4d
  css/maplibre-gl.css                from dist/maplibre-gl.css          sha256 6ab12996c35314b14b2d5fdb0a151bc40c20a94a3b8ef02128c8e82202ce6cf2

To update: copy the new package's files over these the same way, then put their sha256 here.
