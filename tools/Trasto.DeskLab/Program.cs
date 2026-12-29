using Trasto.Pet.Tests;

// Standalone timing process. No test runner or permanently installed job.
return args switch
{
    ["--quick"] => await DeskExercise.Run(false),
    ["--hour"] => await DeskExercise.Run(true),
    _ => 2
};
