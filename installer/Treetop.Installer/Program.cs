using InstallKit;

// The setup and the downloaded versions are in the user's own folders, so neither an update nor uninstalling touches them.
return InstallerHost.Run(args, plan =>
    plan.App(AppBuilder.Create("Treetop")
        .WithPublisher("Otterwerk", "madebyotters@gmail.com")
        .WithDescription("Fetches your builds and starts the version you choose.")
        .WithAppId("io.github.otterwerk.Treetop")
        .WithMainExecutable("Treetop")
        .WithIcon("icon.png")
        .Content(c => c.Payload("Treetop"))
        .Windows(w => w
            .WithUpgradeCode("5b0e6a3c-8f41-4d8e-9a57-2c4f1e7b9d36") // never change this
            // Windows would look for programs that hold the exe and end them itself. RunningApp has closed it by then.
            .Settings(s => s.Property("MSIRESTARTMANAGERCONTROL", "Disable"))
            .Appearance(a => a.Modern().AccentColor("#2F7A4B"))
            .Lifecycle(l => l
                // Every change is saved at once, so ending it is safe. The product's programs keep running.
                .OnLoad(RunningApp.Close)
                .CloseApplication("Treetop.exe", true, 3)
                // As the user who installs it, not as administrator.
                .RunAfterInstall("Treetop.exe", "--installed", c => { c.Elevated = false; c.CheckExitCode = false; })))));
