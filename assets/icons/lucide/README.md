# Lucide icons

The SVG files come from [Lucide](https://lucide.dev/icons/), via
`lucide-static@0.468.0`. The package license is included in `LICENSE`.
The 96 px PNG files are rasterized from those SVGs and tinted at runtime.

To refresh the files, install `lucide-static@0.468.0` and
`@resvg/resvg-js@2.6.2` in a temporary directory, then run
`node tools/sync-lucide.mjs <path-to-node_modules>` from the repository root.
