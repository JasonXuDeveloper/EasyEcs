module interop-host

go 1.22

require easyecs-world v0.0.0

// the module the C# build wrote beside the library; run.sh adds the replace of the published module it depends on
replace easyecs-world => ../../publish/easyecs/go
