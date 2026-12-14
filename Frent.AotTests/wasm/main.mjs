// Runs the test runner's Main under node: node main.mjs [name filter] [--trace=1] [--after=<test>] ...
// AOT_TESTS_* environment variables are turned into --name=value arguments.
import { dotnet } from './_framework/dotnet.js'

const args = process.argv.slice(2);
for (const [name, value] of Object.entries(process.env))
    if (name.startsWith('AOT_TESTS_') && value) args.push(`--${name.slice(10).toLowerCase()}=${value}`);

const { runMainAndExit } = await dotnet.withApplicationArguments(...args).create();
await runMainAndExit();
