import pathlib
import unittest
class DeployWorkflowTests(unittest.TestCase):
    def test_cache_switch_defined_in_deploy_job(self):
        workflow=pathlib.Path(".github/workflows/deploy-staging.yml").read_text()
        deploy=workflow.split("  deploy:\n",1)[1]
        self.assertIn("    env:\n      DHOLE_REFRESH_BASE_IMAGES:",deploy)
        self.assertIn('docker build --pull="$DHOLE_REFRESH_BASE_IMAGES"',deploy)
        self.assertIn("Ensure isolated Analytics database",deploy)
        self.assertIn("Deploy API then Workers",deploy)
