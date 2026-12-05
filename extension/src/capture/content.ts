// The capture content script: injected as a classic script into every frame of a granted origin.
// Built on its own as one file without imports (vite.config.ts).
import { installCapture } from './frames';

installCapture();
