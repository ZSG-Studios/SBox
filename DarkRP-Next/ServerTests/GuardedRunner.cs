// Report managed fixture failures to the invoking process without an unhandled exception.
internal static class GuardedRunner
{
    internal static int Run( Action checks )
    {
        try
        {
            checks();
            return 0;
        }
        catch ( Exception error )
        {
            Console.Error.WriteLine( error );
            return 1;
        }
    }
}
