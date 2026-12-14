using Runwind.Core.Library;
using Runwind.Testing;

namespace Runwind.Sources.Tests;

// The in-memory adapter keeps the same contract as the folder store, so ViewModel tests can trust it.
public class InMemoryLibraryStoreTests : LibraryStoreContract
{
    protected override ILibraryStore CreateStore() => new InMemoryLibraryStore();
}
