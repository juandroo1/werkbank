// Smoke code of the sandbox image, compiled with tsc and tested with node --test by the Docker tests.
export function add(a: number, b: number): number {
  return a + b;
}
